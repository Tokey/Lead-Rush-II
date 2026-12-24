using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// The gun at a wall (user 12-22: "while hitting walls ... can be similar to bf, now it takes the weapon back way too much").
    /// Kinemation's collision layer threw a rifle 40 to 50 degrees up (with the look below the horizon: to the left), began with
    /// a jump of 29 to 39 degrees, and the front of the gun still stood in the wall. Now the gun gives way late and little. One
    /// rule for every soldier, whoever looks at him: the match log keeps the drawn poses, and the side by side replay and the kill
    /// cam look through the eyes of bots with them.
    /// On in live play, off in scripted runs, so old numbers stay comparable: <c>-lr2GunAtWall</c> turns it on there,
    /// <c>-lr2OldWallTuck</c> brings the old layer back everywhere. <c>-lr2WallTuck 0.5</c> scales the new one.
    /// </summary>
    public static class LR2GunAtWall
    {
        private static bool? s_on;
        private static float? s_amount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { s_on = null; s_amount = null; }

        public static bool Enabled => s_on ??= !LR2RunFlags.HasFlag("-lr2OldWallTuck") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2GunAtWall") || LR2RunFlags.ServesPeople);      // a server decides hits with its own bodies: the arms lie there as the players see them
        /// <summary>1 as built, 0 = the gun does not move at a wall.</summary>
        public static float Amount => s_amount ??= Mathf.Clamp(LR2RunFlags.Number("-lr2WallTuck", 1f), 0f, 3f);
    }

    /// <summary>
    /// Where the gun goes at a wall, in its own axes. Knows nothing of the scene, so a console program can run the same file.
    /// </summary>
    public struct LR2WallTuck
    {
        /// <summary>The probe starts this far behind the weapon bone (inside the soldier's own capsule) and runs along the bore.</summary>
        public const float Behind = 0.45f;

        // Free metres ahead of the weapon bone where it begins to give way and where it has given way fully: the camera is 20 to
        // 27 cm further back, pressed against a wall 0 to 6 cm are left.
        private const float NearAt = 0.25f, FullAt = 0.02f;
        private const float Lift = 7f, Side = 8f, Cant = 3f;      // degrees
        private const float Back = 0.03f, Down = 0.012f;          // metres

        // A door edge or a post that the probe loses for less than the hold does not let the gun go.
        private const float InHz = 4f, OutHz = 3f, Damping = 0.9f, Hold = 0.1f;

        private LR2Spring3 _turn, _shift;
        private Vector3 _toTurn, _toShift;
        private float _lost;

        /// <summary>Degrees: x muzzle up, y muzzle to the right, z the top of the gun to the left.</summary>
        public Vector3 Turn => _turn.x;
        /// <summary>Metres: to the right, up, ahead.</summary>
        public Vector3 Shift => _shift.x;
        /// <summary>The gun is where it would be without the wall.</summary>
        public bool Still { get; private set; }

        /// <summary>How far ahead of the weapon bone the probe has to look.</summary>
        public static float Reach(float muzzle) => Mathf.Min(NearAt, muzzle + 0.04f);

        /// <param name="free">metres between the weapon bone and the wall along the bore; below 0 when the wall is behind the bone</param>
        /// <param name="normal">of the wall, in the axes of the gun</param>
        /// <param name="muzzle">metres from the weapon bone to the muzzle</param>
        public void Step(bool hit, float free, Vector3 normal, float muzzle, float amount, float dt)
        {
            if (hit)
            {
                _lost = 0f;
                // away from a wall at the side, up at a wall ahead. No jump where the two cancel out (a low ceiling).
                var away = new Vector2(normal.x, normal.y + 0.6f * Mathf.Max(0f, -normal.z));
                away /= Mathf.Max(away.magnitude, 0.3f);
                float near = Reach(muzzle), t = Mathf.Clamp01((near - free) / (near - FullAt));
                t = t * t * (3f - 2f * t) * amount;
                _toTurn = new Vector3(away.y * Lift, away.x * Side, (Mathf.Max(0f, away.y) - away.x) * Cant) * t;
                _toShift = new Vector3(0f, -Down, -Back) * t;
            }
            else if ((_lost += dt) > Hold) _toTurn = _toShift = Vector3.zero;

            float hz = _toTurn.sqrMagnitude >= _turn.x.sqrMagnitude ? InHz : OutHz;
            _turn.Step(_toTurn, hz, Damping, dt);
            _shift.Step(_toShift, hz, Damping, dt);
            Still = _toTurn == Vector3.zero && _toShift == Vector3.zero && _turn.Calm && _shift.Calm;
            if (Still) { _turn = default; _shift = default; }
        }

        public void Clear()
        {
            this = default;
            Still = true;
        }
    }

    /// <summary>
    /// B354 follow-on (<c>-lr2NoReadyPose</c> for the small tuck above): the gun pulled in at a wall, as in Battlefield 6. It follows the
    /// distance, and the muzzle stays out of the wall: across the chest, up and to the left (the usual one), up when he looks up or only something low is
    /// ahead (high ready), turned away from a wall at the side, or a small dip before a soldier. Poses turn about the wrist on the
    /// grip, so the right hand stays where it is. The numbers were checked against recorded hip poses: hands within reach of the arms,
    /// the gun clear of the eye.
    /// </summary>
    public struct LR2WallReady
    {
        public enum Pose { Low, High, Side, Person }

        /// <summary>The gun begins to give way this far before its muzzle would touch, and has given way fully at <see cref="Full"/>.</summary>
        public const float Early = 0.08f, Full = 0.12f;
        // the wall can stand this close to the weapon bone when he leans on it: the muzzle of a full pose stays behind it
        private const float Nearest = 0.02f;

        // degrees: pitch (up is positive), yaw (to the right), cant (the top to the left). Metres: right, up, back.
        // Long guns take more pitch than these, up to the limits.
        // 12-24, films: muzzle down (60 and 45 degrees to the left, then 26 and 66) took the gun out of the picture, he seemed to hold
        // nothing. Now he carries it across the chest, muzzle up and to the left: sight, handguard and the left hand stay in view. The
        // nearer the wall the further it turns across.
        private const float LowYawMost = 86f;
        private static float LowPitch => Low(0, 24f);
        private static float LowYaw => Low(1, 70f);
        private static float LowCant => Low(2, 0f);
        private const float HighPitch = 55f, HighPitchMost = 75f, HighYaw = 30f;
        private static Vector3 LowShift => new Vector3(Low(3, 0.06f), Low(4, -0.04f), Low(5, 0.07f));
        private static readonly Vector3 HighShift = new Vector3(0.04f, 0.02f, -0.08f);
        private static readonly Vector3 SideShift = new Vector3(-0.04f, -0.05f, -0.05f), PersonShift = new Vector3(-0.03f, -0.02f, -0.10f);
        private static readonly Vector3 SideTurn = new Vector3(10f, 40f, 15f), PersonTurn = new Vector3(-15f, 10f, 8f);

        private const float InTau = 0.055f, OutTau = 0.06f, PoseTau = 0.075f, Hold = 0.1f;   // faster turns the gun at over 600 deg/s
        private const float LookUp = 15f, LookUpOver = 7f;                              // degrees above the horizon, with hysteresis
        private const float SideOn = 0.75f, SideOff = 0.6f;                             // how much of the wall's normal points sideways
        private const float LeftOn = 0.40f, LeftOff = 0.28f;                            // a wall on the left: the low ready would swing the muzzle into it

        // other numbers without a build: -lr2ReadyPose pitch,yaw,cant,right,up,ahead (up, left, top to the left)
        private static float[] s_low;
        private static float Low(int i, float built)
        {
            if (s_low == null)
            {
                string arg = LR2.World.LR2PresenterProbe.Arg("-lr2ReadyPose");
                var parts = string.IsNullOrEmpty(arg) ? System.Array.Empty<string>() : arg.Split(',');
                var got = new float[parts.Length];
                for (int k = 0; k < parts.Length; k++) float.TryParse(parts[k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out got[k]);
                s_low = got;
            }
            return i < s_low.Length ? s_low[i] : built;
        }

        private LR2Glide _weight, _pitch, _yaw, _cant, _right, _up, _back;
        private float _goal, _lost;
        private Pose _pose;

        /// <summary>0..1 (times the amount): how much of the pose is in the gun.</summary>
        public float Weight => _weight.x;
        public Pose Now => _pose;
        public bool Still => _weight.x == 0f && _goal == 0f;
        public Quaternion Turn => Quaternion.Euler(-_pitch.x * _weight.x, _yaw.x * _weight.x, 0f) * Quaternion.AngleAxis(_cant.x * _weight.x, Vector3.forward);
        public Vector3 Shift => new Vector3(_right.x, _up.x, _back.x) * _weight.x;

        /// <summary>How far ahead of the weapon bone the probes have to look.</summary>
        public static float Reach(float muzzle) => muzzle + 0.10f;

        /// <summary>0 with the wall out of reach, 1 from <see cref="Full"/> metres of room on.</summary>
        public static float Near(float free, float muzzle) => Mathf.Clamp01((muzzle + Early - free) / Mathf.Max(0.05f, muzzle + Early - Full));

        /// <param name="free">metres between the weapon bone and the wall along the bore</param>
        /// <param name="normal">of the wall, in the axes of the gun</param>
        /// <param name="upward">y of the same normal in the world: a floor lifts the gun</param>
        /// <param name="person">the nearest thing is a soldier</param>
        /// <param name="lowOnly">nothing before the gun, something lower down</param>
        /// <param name="tip">the muzzle in the axes of the gun, from the weapon bone</param>
        /// <param name="wrist">the wrist on the grip, the same way</param>
        /// <param name="lookPitch">degrees, down is positive</param>
        /// <param name="height">of the weapon bone above the soldier's feet</param>
        public void Step(bool hit, float free, Vector3 normal, float upward, bool person, bool lowOnly, Vector3 tip, Vector3 wrist,
            float lookPitch, float height, float amount, float dt)
        {
            if (hit)
            {
                _lost = 0f;
                // a curve that gives way early: with a straight line the middle of the way left a long muzzle in the wall
                _goal = Mathf.Sin(Near(free, Mathf.Max(0.1f, tip.z)) * Mathf.PI * 0.5f) * amount;

                Pose pose;
                if (person) pose = Pose.Person;
                else if (lowOnly || upward > 0.7f || lookPitch < -(_pose == Pose.High ? LookUpOver : LookUp)) pose = Pose.High;
                else if (normal.x < -(_pose == Pose.Side ? SideOff : SideOn) || normal.x > (_pose == Pose.Side ? LeftOff : LeftOn)) pose = Pose.Side;
                else pose = Pose.Low;

                if (pose == Pose.Low)
                {
                    // crouched with a long gun the muzzle would go into the floor: up instead
                    PoseOf(Pose.Low, normal, tip, wrist, free, out Vector3 t, out Vector3 s);
                    Vector3 low = wrist + Quaternion.Euler(-t.x, t.y, 0f) * Quaternion.AngleAxis(t.z, Vector3.forward) * (tip - wrist) + s;
                    if (height + low.y < 0.03f) pose = Pose.High;
                }
                _pose = pose;
                PoseOf(pose, normal, tip, wrist, free, out Vector3 turn, out Vector3 shift);

                // a gun that has not begun to move takes the pose at once
                if (_weight.x < 0.01f)
                {
                    _pitch = new LR2Glide(turn.x); _yaw = new LR2Glide(turn.y); _cant = new LR2Glide(turn.z);
                    _right = new LR2Glide(shift.x); _up = new LR2Glide(shift.y); _back = new LR2Glide(shift.z);
                }
                else
                {
                    _pitch.Step(turn.x, PoseTau, dt); _yaw.Step(turn.y, PoseTau, dt); _cant.Step(turn.z, PoseTau, dt);
                    _right.Step(shift.x, PoseTau, dt); _up.Step(shift.y, PoseTau, dt); _back.Step(shift.z, PoseTau, dt);
                }
            }
            else if ((_lost += dt) > Hold) _goal = 0f;

            _weight.Step(_goal, _goal > _weight.x ? InTau : OutTau, dt, 0.001f);
        }

        /// <summary>Degrees (pitch, yaw, cant) and metres (right, up, ahead) of a pose at its full.</summary>
        private static void PoseOf(Pose pose, Vector3 normal, Vector3 tip, Vector3 wrist, float free, out Vector3 turn, out Vector3 shift)
        {
            switch (pose)
            {
                case Pose.High:
                    turn = new Vector3(Pitch(tip, wrist, -HighYaw, HighShift.z), -HighYaw, 0f);
                    shift = HighShift;
                    break;
                case Pose.Side:
                    turn = new Vector3(SideTurn.x, normal.x < 0f ? -SideTurn.y : SideTurn.y, SideTurn.z);
                    shift = SideShift;
                    break;
                case Pose.Person:
                    turn = PersonTurn;
                    shift = PersonShift;
                    break;
                default:
                    turn = new Vector3(LowPitch, -Across(tip, wrist, free), LowCant);
                    shift = LowShift;
                    break;
            }
        }

        /// <summary>Degrees to the left that keep the muzzle of the low pose behind the wall, never less than the pose's own.</summary>
        private static float Across(Vector3 tip, Vector3 wrist, float free)
        {
            Vector3 p = Quaternion.Euler(-LowPitch, 0f, 0f) * Quaternion.AngleAxis(LowCant, Vector3.forward) * (tip - wrist);
            float room = Mathf.Max(Nearest, free - 0.05f) - wrist.z - LowShift.z;       // ahead of the wrist
            float length = Mathf.Max(0.01f, Mathf.Sqrt(p.x * p.x + p.z * p.z));
            float need = (Mathf.Acos(Mathf.Clamp(room / length, -1f, 1f)) + Mathf.Atan2(p.x, p.z)) * Mathf.Rad2Deg;
            return Mathf.Clamp(need, LowYaw, LowYawMost);
        }

        /// <summary>Degrees of pitch up that keep the muzzle of the high pose behind the nearest wall, never less than the pose's own.</summary>
        private static float Pitch(Vector3 tip, Vector3 wrist, float yaw, float back)
        {
            Vector3 p = tip - wrist;
            float sin = Mathf.Sin(yaw * Mathf.Deg2Rad), cos = Mathf.Cos(yaw * Mathf.Deg2Rad);
            float room = (Nearest - wrist.z - back + p.x * sin) / cos;          // what is left for the barrel after the yaw
            float length = Mathf.Max(0.01f, Mathf.Sqrt(p.y * p.y + p.z * p.z));
            float bore = Mathf.Atan2(p.y, p.z), bent = Mathf.Acos(Mathf.Clamp(room / length, -1f, 1f));
            return Mathf.Clamp((bent - bore) * Mathf.Rad2Deg, HighPitch, HighPitchMost);
        }

        public void Clear() => this = default;
    }
}
