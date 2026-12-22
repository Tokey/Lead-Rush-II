using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B60e: the index finger of the right hand. It lies straight along the gun above the trigger guard until a round is near
    /// (sights up, fire held, a round just fired, or a bot with its sights close to an enemy it sees), then it takes the grip
    /// pose of the animation, on the trigger. Each round bends it back a little. Only the three bones of this finger turn, so
    /// the hand, the gun and the line of the round stay where they are. <see cref="GenericBoneMirror"/> runs it after it has
    /// posed the fingers, so the killcam and the pose log record the result. The gun models have no trigger part to move.
    /// Off in scripted runs unless <c>-lr2TriggerFinger</c>; <c>-lr2NoTriggerFinger</c> turns it off everywhere.
    /// </summary>
    public sealed class LR2TriggerFinger
    {
        private const float StraightenSeconds = 0.18f, CurlSeconds = 0.06f, ClipFadeSeconds = 0.12f;
        private const float HoldAfterShotSeconds = 1f;      // no flutter between the rounds of a slow string
        private const float PullInSeconds = 0.040f, PullBackSeconds = 0.070f;
        private const float GateDegrees = 8f;
        private const float ProximalPull = 2f, MiddlePull = 8f, TipPull = 8f;   // degrees; about 6 mm at the pad

        private static bool? s_on;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => s_on = null;

        public static bool Enabled => s_on ??= !LR2RunFlags.HasFlag("-lr2NoTriggerFinger") &&
                                               (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2TriggerFinger"));

        private readonly Transform _proximal, _middle, _tip, _end;
        private float _rest = 1f, _clip, _pull;

        public LR2TriggerFinger(Transform proximal, Transform middle, Transform tip, Transform end)
        {
            _proximal = proximal; _middle = middle; _tip = tip; _end = end;
        }

        /// <summary>Call once a frame, after the finger bones have their pose from the animation.</summary>
        public void Apply(SoldierController soldier, LR2.AI.BotController bot)
        {
            if (soldier == null || _proximal == null || _middle == null || _tip == null) return;
            var gun = soldier.ActiveFirearm;
            if (gun == null || gun.Muzzle == null) { _clip = 0f; _pull = 0f; return; }

            float dt = Time.deltaTime;
            // reloads, swaps, throws and inspects move this hand themselves: the finger is theirs
            bool busy = gun.IsReloading || soldier.IsSwitchingWeapon || soldier.IsThrowingGrenade ||
                        soldier.IsEditingAttachments || soldier.IsIntroInspecting;
            _clip = Mathf.MoveTowards(_clip, busy ? 0f : 1f, dt / ClipFadeSeconds);

            float since = Time.time - gun.TriggerShotAt;
            bool shotNow = since >= 0f && since < PullInSeconds;
            bool near = !soldier.IsSprinting && (soldier.IsAiming || gun.TriggerHeld || since < HoldAfterShotSeconds || InGate(soldier, bot));
            float target = near ? 0f : 1f;
            _rest = Mathf.MoveTowards(_rest, target, dt / (target > _rest ? StraightenSeconds : CurlSeconds));
            if (shotNow) _rest = 0f;        // the finger is on the trigger in the frame the round leaves
            _pull = Mathf.MoveTowards(_pull, shotNow ? 1f : 0f, dt / (shotNow ? PullInSeconds : PullBackSeconds));

            if (_clip <= 0f) return;
            float straight = _rest * _clip, pull = _pull * (1f - _rest) * _clip;
            if (straight <= 0f && pull <= 0f) return;

            var muzzle = gun.Muzzle;
            Vector3 forward = muzzle.forward, up = muzzle.up, right = muzzle.right;
            if (straight > 0f)
            {
                // the first bone leans a little away from the gun, so that the finger lies on its side and not in it
                float side = Vector3.Dot(_proximal.position - muzzle.position, right) < 0f ? -1f : 1f;
                Point(_proximal, _middle.position - _proximal.position, (forward + up * 0.10f + right * (side * 0.10f)).normalized, straight);
                Vector3 along = (forward + up * 0.04f).normalized;
                Point(_middle, _tip.position - _middle.position, along, straight);
                Point(_tip, TipDirection(), along, straight);
            }
            if (pull > 0f)
            {
                Bend(_proximal, _middle.position - _proximal.position, -forward, ProximalPull * pull);
                Bend(_middle, _tip.position - _middle.position, -forward, MiddlePull * pull);
                Bend(_tip, TipDirection(), -forward, TipPull * pull);
            }
        }

        private static bool InGate(SoldierController soldier, LR2.AI.BotController bot)
        {
            if (bot == null) return false;
            var seen = bot.Blackboard;
            if (!seen.targetVisible || seen.target == null || !seen.target.IsAlive) return false;
            return Vector3.Angle(soldier.AimDirection, seen.target.ChestPosition - soldier.AimOrigin) < GateDegrees;
        }

        // without an end bone the last segment goes on in the direction the bone sits from its parent
        private Vector3 TipDirection() => _end != null ? _end.position - _tip.position : _tip.rotation * _tip.localPosition;

        private static void Point(Transform bone, Vector3 have, Vector3 want, float share)
        {
            if (have.sqrMagnitude < 1e-10f) return;
            have.Normalize();
            bone.rotation = Quaternion.FromToRotation(have, Vector3.Slerp(have, want, share)) * bone.rotation;
        }

        /// <summary>Turns a segment toward <paramref name="toward"/> by a few degrees: the pad of the finger goes to the rear.</summary>
        private static void Bend(Transform bone, Vector3 segment, Vector3 toward, float degrees)
        {
            Vector3 axis = Vector3.Cross(segment.normalized, toward);
            if (axis.sqrMagnitude < 0.04f) return;
            bone.rotation = Quaternion.AngleAxis(degrees, axis.normalized) * bone.rotation;
        }
    }
}
