using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    // A soldier who has the knife in his hand, as others see him. Play holds it before the eye: from outside both arms were stuck out level in
    // front of the chest, and he ran like that. Now he stands like a man who fights with a knife: low, the left side ahead, the open left hand
    // guarding the throat, the blade back at the ribs and pointing at you. Running, the arms pump against the legs. Drawn only, as all of this
    // class: a stab goes the way play has it, the reach and the time are the game's. -lr2NoKnifeStance: as before.
    public sealed partial class LR2BodyLife
    {
        private static readonly bool s_knifeStance = !LR2RunFlags.HasFlag("-lr2NoKnifeStance");
        private float _knife, _guard, _knifeFeet, _knifePump, _knifePumpSpeed, _knifeClock;      // weights 0..1, the beat of the legs -1..1
        private const float BladeFlat = 32f;       // degrees the fist is turned out: its flat to the man before him, not its edge, or the blade is a hair
        private Transform _kRight, _kLeft, _kIndex, _kLittle;
        private bool _knuckles;

        /// <summary>How far he is in the stance; <paramref name="run"/>: how much of it is a run.</summary>
        private float KnifeStance(float dt, LR2Item item, Vector3 footL, Vector3 footR, Quaternion frame, bool sprint, float pace, float moving, out float run)
        {
            bool has = s_knifeStance && s_gestures && item is LR2Melee && !_soldier.IsQuickMelee && !LR2Execution.IsAttacker(_soldier);
            // the blow itself is the game's; as soon as it is spent he takes his guard again
            bool on = has && (!_soldier.IsStabbing || _stabFor > 0.40f) && !_soldier.IsThrowingGrenade;
            bool guards = has && !_soldier.IsThrowingGrenade;                             // the left hand keeps its guard while the right one stabs
            if (!has) _knife = _guard = 0f;                                               // another thing in the hands: CarryOver takes him there
            else if (_fresh) { _knife = on ? 1f : 0f; _guard = guards ? 1f : 0f; }
            else
            {
                _knife = Mathf.MoveTowards(_knife, on ? 1f : 0f, dt / (on ? 0.2f : 0.1f));
                _guard = Mathf.MoveTowards(_guard, guards ? 1f : 0f, dt / (guards ? 0.2f : 0.1f));
            }
            run = Smooth(sprint ? 1f : (pace - 3.2f) / 1.6f) * moving;
            if (_guard <= 0f) { _knife = 0f; _knifePump = _knifePumpSpeed = 0f; _knifeFeet = 0f; return 0f; }
            _knifeClock += dt;
            // right foot ahead: 1, left foot ahead: -1
            float stride = Mathf.Clamp(Vector3.Dot(footR - footL, frame * Vector3.forward) / 0.42f, -1f, 1f) * moving;
            if (_fresh) { _knifePump = stride; _knifePumpSpeed = 0f; }
            else Spring(ref _knifePump, ref _knifePumpSpeed, stride, 0.025f, dt);
            return Smooth(_knife);
        }

        /// <summary>Standing still he sets his feet: the left one ahead, then the right one back.</summary>
        private void KnifeFeet(float dt, float k, bool still, Quaternion frame, ref Vector3 footL, ref Vector3 footR, ref Quaternion footRTurn)
        {
            _knifeFeet = Mathf.MoveTowards(_knifeFeet, k > 0.5f && still ? 1f : 0f, dt / 0.34f);
            if (_knifeFeet <= 0f) return;
            float l = Mathf.Clamp01(_knifeFeet * 2f), r = Mathf.Clamp01(_knifeFeet * 2f - 1f);
            footL += frame * new Vector3(-0.02f, 0f, 0.17f) * Smooth(l) + Vector3.up * (0.05f * Mathf.Sin(Mathf.PI * l));
            footR += frame * new Vector3(0.05f, 0f, -0.17f) * Smooth(r) + Vector3.up * (0.05f * Mathf.Sin(Mathf.PI * r));
            footRTurn = Quaternion.AngleAxis(24f * Smooth(r), Vector3.up) * footRTurn;
        }

        private void KnifeHands(float k, float guard, float run, float flight, float moving, float tension, LR2Item item, Quaternion frame, Vector3 rWas, Quaternion rWasTurn,
                                ref Vector3 lAt, ref Quaternion lTurn, ref Vector3 rAt, ref Quaternion rTurn)
        {
            if (!_knuckles)
            {
                _knuckles = true;
                _kRight = _mirror.GetVisualBone(HumanBodyBones.RightMiddleProximal);
                _kLeft = _mirror.GetVisualBone(HumanBodyBones.LeftMiddleProximal);
                _kIndex = _mirror.GetVisualBone(HumanBodyBones.LeftIndexProximal);
                _kLittle = _mirror.GetVisualBone(HumanBodyBones.LeftLittleProximal);
            }
            if (_kRight == null || _kLeft == null || _kIndex == null || _kLittle == null) return;
            float t = _knifeClock, more = 1f + 0.6f * tension;
            // the hands are never still: the blade feels for an opening, the guard shifts against it
            Vector3 restless = new Vector3(Mathf.Sin(t * 2.3f) + 0.5f * Mathf.Sin(t * 5.1f + 1f), Mathf.Sin(t * 3.1f + 2f), Mathf.Sin(t * 1.9f) + 0.4f * Mathf.Sin(t * 4.3f)) * (0.014f * more * (1f - run));
            float walk = _knifePump * (1f - run) * 0.3f, arm = 0.5f - 0.5f * _knifePump;          // 1: the right arm is ahead, with the left foot

            Vector3 r = Vector3.Lerp(new Vector3(0.06f, -0.29f, 0.25f - 0.12f * walk), Vector3.Lerp(new Vector3(0.11f, -0.38f, -0.12f), new Vector3(-0.03f, -0.21f, 0.29f), arm), run);
            Vector3 l = Vector3.Lerp(new Vector3(0.11f, -0.17f, 0.27f + 0.08f * walk), Vector3.Lerp(new Vector3(0.05f, -0.20f, 0.30f), new Vector3(-0.11f, -0.38f, -0.12f), arm), run);
            if (flight > 0f)      // in a long jump the arms leave the guard a little and keep the balance, one against the other
            {
                r += new Vector3(0.11f + 0.04f * FlyWave(0.9f), 0.03f + 0.07f * FlyWave(0.6f), -0.04f - 0.05f * FlyWave(0f)) * flight;
                l += new Vector3(-0.19f + 0.05f * FlyWave(1.7f), -0.03f - 0.08f * FlyWave(0.6f), -0.06f + 0.06f * FlyWave(0f)) * flight;
            }
            r = _rUp.position + frame * (r + restless);
            l = _lUp.position + frame * (l - restless * 0.8f);
            Vector3 blade = frame * Vector3.Slerp(new Vector3(-0.44f, 0.66f, 0.61f).normalized, Vector3.Slerp(new Vector3(0.05f, 0.35f, 0.94f), new Vector3(-0.30f, 0.80f, 0.52f), arm).normalized, run);
            blade = Quaternion.AngleAxis(restless.x * 420f, Vector3.up) * Quaternion.AngleAxis(restless.y * 300f, frame * Vector3.right) * blade;

            // the knife keeps its place in the fist: the hand is turned so that the blade points there and the wrist is as straight as the grip allows
            Quaternion undo = Quaternion.Inverse(rWasTurn);
            Vector3 bladeIn = undo * item.transform.up, alongIn = undo * (_kRight.position - rWas);
            Vector3 elbow = _rUp.position + frame * Vector3.Lerp(new Vector3(0.14f, -0.25f, -0.10f), Vector3.Lerp(new Vector3(0.10f, -0.16f, -0.24f), new Vector3(0.08f, -0.28f, 0.03f), arm), run);
            Vector3 along = Vector3.ProjectOnPlane(r - elbow, blade), hand = Vector3.ProjectOnPlane(alongIn, bladeIn);
            Quaternion rTo = rTurn;
            if (along.sqrMagnitude > 1e-6f && hand.sqrMagnitude > 1e-8f) rTo = Quaternion.AngleAxis(BladeFlat * (1f - run), blade) * Quaternion.LookRotation(along, blade) * Quaternion.Inverse(Quaternion.LookRotation(hand, bladeIn));

            // the left hand: a loose fist before the chest, in line with the forearm; running it swings like a fist, thumb up
            Quaternion lUndo = Quaternion.Inverse(_lHand.rotation);
            Vector3 fingers = lUndo * (_kLeft.position - _lHand.position), thumb = lUndo * (_kIndex.position - _kLittle.position);
            Vector3 lElbow = _lUp.position + frame * Vector3.Lerp(new Vector3(-0.10f, -0.27f, 0.10f), Vector3.Lerp(new Vector3(-0.08f, -0.28f, 0.03f), new Vector3(-0.10f, -0.16f, -0.24f), arm), run);
            Vector3 way = Vector3.Slerp((l - lElbow).normalized, frame * new Vector3(0.28f, 0.80f, 0.53f), 0.12f * (1f - run)), up = Vector3.Slerp(frame * new Vector3(0.45f, 0.35f, -0.82f), Vector3.up, run);
            Quaternion lTo = lTurn;
            if (Vector3.Cross(fingers, thumb).sqrMagnitude > 1e-9f) lTo = Quaternion.LookRotation(way, up) * Quaternion.Inverse(Quaternion.LookRotation(fingers, thumb));

            rAt = Vector3.Lerp(rAt, r, k); rTurn = Quaternion.Slerp(rTurn, rTo, k);
            lAt = Vector3.Lerp(lAt, l, guard); lTurn = Quaternion.Slerp(lTurn, lTo, guard);
        }

        private void KnifeFingers(float guard, float run)
        {
            var lh = LeftHand();
            lh?.Pose(HandShape.Staggered(HandShape.Guard, HandShape.Loose, run).Alive(_knifeClock, Mathf.Lerp(4f, 2f, run), _seedHand), guard);
        }

        /// <summary>Elbows down and back, close to the ribs.</summary>
        private void KnifeElbows(float k, float guard, float run, Quaternion frame)
        {
            Toward(_rUp, _rLow, _rHand, frame * Vector3.Lerp(new Vector3(0.45f, -0.6f, -0.65f), new Vector3(0.25f, -0.5f, -0.8f), run), k);
            Toward(_lUp, _lLow, _lHand, frame * Vector3.Lerp(new Vector3(-0.45f, -0.9f, 0f), new Vector3(-0.25f, -0.5f, -0.8f), run), guard);
        }

        /// <summary>Turns an arm about the line from shoulder to hand until the elbow points to <paramref name="pole"/>; the hand stays.</summary>
        private static void Toward(Transform upper, Transform lower, Transform hand, Vector3 pole, float w)
        {
            Vector3 axis = hand.position - upper.position;
            if (axis.sqrMagnitude < 1e-4f) return;
            axis.Normalize();
            Vector3 elbow = Vector3.ProjectOnPlane(lower.position - upper.position, axis), to = Vector3.ProjectOnPlane(pole, axis);
            if (elbow.sqrMagnitude < 1e-5f || to.sqrMagnitude < 1e-5f) return;
            hand.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
            upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(elbow, to, axis) * w, axis) * upper.rotation;
            hand.SetPositionAndRotation(at, turn);
        }
    }
}
