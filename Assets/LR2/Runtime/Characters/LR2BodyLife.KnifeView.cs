using System;
using System.Globalization;
using System.IO;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    // 01-01, owner: "there are a few animation glitches". The knife carried in the hand (key 3), as he sees it himself: the blade lay edge on
    // to the eye, a thin line behind the sleeve, the other hand was a rim at the lower edge, and for a third of a second after the rifle
    // was gone nothing was in the picture. Only the picture, as everything in LR2BodyLife.View: the strike, its time and its reach are play's.
    // -lr2NoKnifeView: as before.
    public sealed partial class LR2BodyLife
    {
        private static readonly bool s_knifeView = !LR2RunFlags.HasFlag("-lr2NoKnifeView");

        /// <summary>Both hands in the space of the eye (x right, y up, z ahead).</summary>
        private struct KnifePose
        {
            public Vector3 fist, blade;              // the right wrist, and where the blade points
            public float roll;                       // degrees round the blade
            public Vector3 palm, fingers, faces;     // the left wrist, where its fingers and its palm point
            public float curl;

            public static KnifePose Mix(in KnifePose a, in KnifePose b, float w) => new KnifePose
            {
                fist = Vector3.Lerp(a.fist, b.fist, w), blade = Vector3.Slerp(a.blade, b.blade, w), roll = Mathf.LerpAngle(a.roll, b.roll, w),
                palm = Vector3.Lerp(a.palm, b.palm, w), fingers = Vector3.Slerp(a.fingers, b.fingers, w), faces = Vector3.Slerp(a.faces, b.faces, w), curl = Mathf.Lerp(a.curl, b.curl, w)
            };
        }

        private static KnifePose Of(Vector3 fist, Vector3 blade, float roll, Vector3 palm, Vector3 fingers, Vector3 faces, float curl) =>
            new KnifePose { fist = fist, blade = blade.normalized, roll = roll, palm = palm, fingers = fingers.normalized, faces = faces.normalized, curl = curl };

        // the point forward over the fist, the other hand a loose fist low before the chest
        private static readonly KnifePose KnifeStill = Of(new Vector3(0.175f, -0.165f, 0.34f), new Vector3(-0.38f, 0.70f, 0.60f), 32f,
                                                          new Vector3(-0.150f, -0.235f, 0.31f), new Vector3(0.30f, 0.55f, 0.78f), new Vector3(0.90f, -0.25f, -0.17f), 0.30f);
        private static readonly KnifePose KnifeRun = Of(new Vector3(0.205f, -0.190f, 0.32f), new Vector3(-0.30f, 0.50f, 0.81f), 32f,
                                                        new Vector3(-0.215f, -0.235f, 0.31f), new Vector3(0.20f, 0.60f, 0.78f), new Vector3(0.60f, -0.62f, 0.50f), 1f);
        private static readonly Vector3 KnifeShoulder = new Vector3(0.20f, -0.30f, -0.07f);

        private float _knifeRun, _knifeOwn, _knifeLow, _laidAt = -10f;
        private Vector3 _knifeSway, _knifeRest;
        private bool _knifeFresh = true;
        private Action<Transform> _keepBone;
        private LR2Hand _leftHand;
        private int _seedHand;

        private LR2Hand LeftHand()
        {
            if (_leftHand == null || _leftHand.Hand != _lHand) { _leftHand = LR2Hand.Of(b => _mirror.GetVisualBone(b), _lHand, true); _seedHand = _soldier.GetEntityId().GetHashCode() & 63; }
            return _leftHand;
        }
        private Transform _lIndex, _lLittle;

        /// <summary>The knife in the hand, drawn. False: as play has it (a strike, the quick knife).</summary>
        private bool KnifeInView(float dt, Transform eye, LR2Melee knife, bool quick, bool switching)
        {
            if (!s_knifeView || quick) { _knifeFresh = true; return false; }
            float since = Time.time - _equippedAt;
            if (_knifeFresh) { _knifeFresh = false; _knifeRun = _soldier.IsSprinting ? 1f : 0f; _knifeOwn = since < 0.1f ? 1f : 0f; _knifeLow = 0f; _knifeSway = Vector3.zero; _knifeRest = Vector3.zero; }
            bool stabs = knife.SinceStab >= 0f && knife.SinceStab < LR2KnifeWay.Seconds - 0.05f || _soldier.IsThrowingGrenade;
            _knifeOwn = Mathf.MoveTowards(_knifeOwn, stabs ? 0f : 1f, dt / (stabs ? 0.05f : 0.20f));
            _knifeRun = Mathf.MoveTowards(_knifeRun, _soldier.IsSprinting ? 1f : 0f, dt / 0.22f);
            float w = Smooth(_knifeOwn);
            // getting up, the clip of the body has both shoulders: out of a strike in that second, sleeve and collar went through the lens. The
            // shoulders and the guard stay where they are seen then, only the hand with the knife strikes
            _knifeLow = Mathf.MoveTowards(_knifeLow, Time.time - _laidAt < 0.75f ? 1f : 0f, dt / (Time.time - _laidAt < 0.75f ? 0.06f : 0.25f));
            float body = Mathf.Max(w, Smooth(_knifeLow));
            if (body <= 0f) return false;

            Transform item = knife.transform;
            item.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
            _rHand.GetPositionAndRotation(out Vector3 rAt, out Quaternion rTurn);
            _lHand.GetPositionAndRotation(out Vector3 lAt, out Quaternion lTurn);

            // steps, breath and sway: what play's own knife does round its slow mean goes on
            Vector3 play = eye.InverseTransformPoint(at);
            float settle = Mathf.Clamp01((since - 0.55f) / 0.3f);
            if (settle <= 0f || stabs) _knifeRest = play;
            else _knifeRest = Vector3.Lerp(_knifeRest, play, 1f - Mathf.Exp(-dt * 3f));
            Vector3 sway = Vector3.ClampMagnitude((play - _knifeRest) * Mathf.Lerp(1.8f, 1f, _knifeRun), 0.035f) * settle;       // walking, one saw hardly any of it

            KnifePose p = Tried(KnifePose.Mix(KnifeStill, KnifeRun, Smooth(_knifeRun)));
            // it comes up from under the picture at once, point first, and sinks away before the gun comes
            float below = Mathf.Pow(1f - Mathf.Clamp01(since / 0.24f), 2.2f), gone = switching ? Mathf.Pow(_soldier.SwitchShare, 3f) : 0f;
            Vector3 low = new Vector3(0.05f, -0.24f, -0.05f) * below + new Vector3(0.03f, -0.30f, -0.05f) * gone;
            p.fist += low + sway;
            p.palm += new Vector3(-0.06f, -0.16f, -0.04f) * Mathf.Pow(1f - Mathf.Clamp01((since - 0.06f) / 0.28f), 2f) + new Vector3(-0.05f, -0.28f, -0.05f) * gone + new Vector3(-sway.x, sway.y, -sway.z) * 0.7f;       // the other hand swings against it
            p.blade = Quaternion.Euler(-26f * below + 24f * gone - 200f * sway.y, 20f * below + 200f * sway.x, 0f) * p.blade;

            _views = 0;
            for (int i = 0; i < 6; i++) ViewKeepBone(Arm(i));
            ViewKeepBone(item);
            Quaternion look = eye.rotation;
            Quaternion onHand = Quaternion.Inverse(rTurn) * turn;
            Vector3 inHand = Quaternion.Inverse(rTurn) * (at - rAt);
            Vector3 blade = look * p.blade, face = look * Vector3.back;
            // the blade is the up axis of the knife; its flat is turned to the eye
            Quaternion held = Quaternion.AngleAxis(p.roll, blade) * Quaternion.LookRotation(Vector3.ProjectOnPlane(face, blade), blade);
            Quaternion fist = held * Quaternion.Inverse(onHand);
            ArmInView(_rUp, _rLow, _rHand, eye, KnifeShoulder, Vector3.Lerp(rAt, eye.TransformPoint(p.fist), w), Quaternion.Slerp(rTurn, fist, w), new Vector3(0.80f, -0.60f, -0.1f), body);

            Quaternion open = OpenHand(look * p.fingers, look * p.faces);
            ArmInView(_lUp, _lLow, _lHand, eye, new Vector3(-KnifeShoulder.x, KnifeShoulder.y, KnifeShoulder.z), Vector3.Lerp(lAt, eye.TransformPoint(p.palm), body), Quaternion.Slerp(lTurn, open, body), new Vector3(-0.80f, -0.60f, -0.1f), body);
            // half closed and ready while he stands, a loose hand that swings with the arm when he runs; the fingers never quite still
            var lh = LeftHand();
            if (lh != null)
            {
                HandShape shape = HandShape.Staggered(HandShape.Guard, HandShape.Loose, (p.curl - 0.3f) / 0.7f).Alive(Time.time, Mathf.Lerp(4.5f, 2f, _knifeRun), _seedHand);
                lh.Pose(shape, body, _keepBone ??= ViewKeepBone);
            }
            _rHand.GetPositionAndRotation(out rAt, out rTurn);
            item.SetPositionAndRotation(rAt + rTurn * inHand, rTurn * onHand);          // last: it hangs under the right hand
            ViewDone();
            if (s_trace != null) s_trace.WriteLine(string.Format(CultureInfo.InvariantCulture, "view_Knife {0} since {1:F3} own {2:F2} play {3:F3} {4:F3} {5:F3} sway {6:F3} {7:F3} {8:F3}", Time.frameCount, since, w, play.x, play.y, play.z, sway.x, sway.y, sway.z));
            return true;
        }

        private static void ArmInView(Transform up, Transform low, Transform hand, Transform eye, Vector3 shoulder, Vector3 at, Quaternion turn, Vector3 elbow, float w)
        {
            Vector3 to = eye.TransformPoint(shoulder);
            // a hand out of reach takes the shoulder with it: an arm is never stretched
            float arm = (Vector3.Distance(up.position, low.position) + Vector3.Distance(low.position, hand.position)) * 0.97f, far = Vector3.Distance(to, at);
            if (far > arm) to += (at - to) * (1f - arm / far);
            up.position = Vector3.Lerp(up.position, to, w);
            Quaternion wrist = Quaternion.Inverse(low.rotation) * hand.rotation;       // as the clip has it: the sleeve end sits round the glove
            RetargetProxy.Solve(up, low, hand, at, turn, 1f);
            LR2Execution.BendArm(up, low, hand, Vector3.Slerp(low.position - (up.position + hand.position) * 0.5f, eye.rotation * elbow, w));
            RollForearm(low, hand, wrist, 0.8f * w);
        }

        // a hand turned about the arm takes the forearm along, or the end of the sleeve stands open beside the glove like a tube
        private static void RollForearm(Transform low, Transform hand, Quaternion wrist, float share)
        {
            Vector3 axis = low.InverseTransformPoint(hand.position).normalized;
            Quaternion off = Quaternion.Inverse(low.rotation) * hand.rotation * Quaternion.Inverse(wrist);
            if (off.w < 0f) off = new Quaternion(-off.x, -off.y, -off.z, -off.w);
            float along = off.x * axis.x + off.y * axis.y + off.z * axis.z;
            float angle = Mathf.Clamp(2f * Mathf.Atan2(along, off.w) * Mathf.Rad2Deg, -100f, 100f);
            Quaternion keep = hand.rotation;
            low.rotation = low.rotation * Quaternion.AngleAxis(angle * share, axis);
            hand.rotation = keep;
        }

        private Quaternion OpenHand(Vector3 fingers, Vector3 palm)
        {
            if (_lKnuckle == null) _lKnuckle = _mirror.GetVisualBone(HumanBodyBones.LeftMiddleProximal);
            if (_lIndex == null) { _lIndex = _mirror.GetVisualBone(HumanBodyBones.LeftIndexProximal); _lLittle = _mirror.GetVisualBone(HumanBodyBones.LeftLittleProximal); }
            if (_lKnuckle == null || _lIndex == null || _lLittle == null) return _lHand.rotation;
            Vector3 along = (_lKnuckle.position - _lHand.position).normalized, inner = -Vector3.Cross(along, _lIndex.position - _lLittle.position).normalized;
            palm = Vector3.ProjectOnPlane(palm, fingers).normalized;
            return Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(Quaternion.LookRotation(along, inner)) * _lHand.rotation;
        }

        // for trying holds out without a build: -lr2KnifeViews <file>, seventeen numbers a line (fist, blade, roll, palm, fingers, faces, curl), eight frames each
        private static readonly float[] s_tries = Tries();
        private static float[] Tries()
        {
            string file = LR2.World.LR2PresenterProbe.Arg("-lr2KnifeViews");
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
            return Array.ConvertAll(File.ReadAllText(file).Split(new[] { ' ', '\t', '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries), x => float.Parse(x, CultureInfo.InvariantCulture));
        }

        private KnifePose Tried(KnifePose p)
        {
            if (s_tries == null || s_tries.Length < 17) return p;
            int n = s_tries.Length / 17, i = Mathf.Clamp((int)((Time.time - _equippedAt) * 60f + 0.5f) / 8, 0, 100000) % n * 17;
            var t = s_tries;
            return Of(new Vector3(t[i], t[i + 1], t[i + 2]), new Vector3(t[i + 3], t[i + 4], t[i + 5]), t[i + 6], new Vector3(t[i + 7], t[i + 8], t[i + 9]),
                      new Vector3(t[i + 10], t[i + 11], t[i + 12]), new Vector3(t[i + 13], t[i + 14], t[i + 15]), t[i + 16]);
        }
    }
}
