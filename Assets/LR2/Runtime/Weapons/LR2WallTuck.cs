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

        public static bool Enabled => s_on ??= !LR2RunFlags.HasFlag("-lr2OldWallTuck") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2GunAtWall") || ServesPeople);
        /// <summary>A server program that waits for its players looks like a scripted run to itself. It decides their hits with its own
        /// bodies, so a soldier's arms have to lie there as the players see them.</summary>
        private static bool ServesPeople => LR2RunFlags.HasFlag("-lr2Server") && !LR2RunFlags.HasFlag("-lr2NetAuto") && !LR2RunFlags.HasFlag("-lr2NetTest");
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
}
