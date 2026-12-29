using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// 12-22 (user: "can the tac-reload anim be improved? Still looks janky"): the time of a tactical reload, shared out by what the
    /// hands do. Kinemation has empty reloads only. Played at one speed up to the new magazine, such a clip lets the hand wait out
    /// of the picture and at the magazine well and has no time left for the push home and the way back to the grip. Here the clip runs
    /// fast where nothing moves (up to 2.7 times), slowly where the magazine goes in, and stops once it sits: <see cref="TimeOut"/>
    /// of the time to the ammo is over then, the rest belongs to <see cref="LR2ReloadReturn"/>. When the rounds are in the gun has not
    /// changed. The points were laid out from the curves of the clips: turn and way of the gun, way of the hand while it is in the picture.
    /// </summary>
    public sealed class LR2ReloadTiming
    {
        /// <summary>The left hand on the magazine that sits in the gun, in the space of the weapon bone.</summary>
        public readonly Pose hold;
        private readonly float[] _x, _y, _m;     // share of the time to the ammo, share of the clip, slope

        private LR2ReloadTiming(Pose hold, float[] x, float[] y)
        {
            this.hold = hold;
            _x = x; _y = y; _m = new float[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                float before = i > 0 ? Rise(i - 1) : Rise(0), after = i < x.Length - 1 ? Rise(i) : before;
                if (i == 0 || i == x.Length - 1) { _m[i] = i == 0 ? after : before; continue; }
                float a = x[i] - x[i - 1], b = x[i + 1] - x[i];
                _m[i] = 3f * (a + b) / ((2f * b + a) / before + (b + 2f * a) / after);   // no overshoot between two points
            }
        }

        private float Rise(int i) => (_y[i + 1] - _y[i]) / (_x[i + 1] - _x[i]);

        /// <summary>Share of the time to the ammo at which the clip is taken out.</summary>
        public float TimeOut => _x[_x.Length - 1];

        /// <summary>Share of the clip that is shown at a share of the time to the ammo.</summary>
        public float At(float time)
        {
            int n = _x.Length;
            if (time <= 0f) return 0f;
            if (time >= _x[n - 1]) return _y[n - 1];
            int i = 0;
            while (i < n - 2 && time >= _x[i + 1]) i++;
            float h = _x[i + 1] - _x[i], u = (time - _x[i]) / h, v = 1f - u;
            return (1f + 2f * u) * v * v * _y[i] + u * v * v * h * _m[i] + u * u * (3f - 2f * u) * _y[i + 1] - u * u * v * h * _m[i + 1];
        }

        /// <summary>Share of the time to the ammo at which this share of the clip is shown.</summary>
        public float When(float share)
        {
            float a = 0f, b = TimeOut;
            for (int i = 0; i < 24; i++)
            {
                float c = (a + b) * 0.5f;
                if (At(c) < share) a = c; else b = c;
            }
            return b;
        }

        private static readonly LR2ReloadTiming
            Ak = new LR2ReloadTiming(new Pose(new Vector3(-0.0424f, -0.1886f, -0.0153f), new Quaternion(-0.1335f, -0.9556f, -0.2424f, 0.1012f)),
                new[] { 0f, .155f, .245f, .362f, .450f, .515f, .608f, .684f, .762f, .835f, .890f },
                new[] { 0f, .080f, .121f, .170f, .220f, .270f, .320f, .360f, .420f, .448f, .466f }),
            Fal = new LR2ReloadTiming(new Pose(new Vector3(-0.0645f, -0.1477f, 0.0016f), new Quaternion(-0.2017f, -0.8879f, -0.4009f, 0.1013f)),
                new[] { 0f, .170f, .255f, .355f, .476f, .576f, .655f, .734f, .780f, .822f, .885f },
                new[] { 0f, .080f, .120f, .160f, .210f, .305f, .345f, .385f, .425f, .439f, .461f }),
            Mk18 = new LR2ReloadTiming(new Pose(new Vector3(-0.0521f, -0.1858f, -0.0162f), new Quaternion(-0.1579f, -0.9066f, -0.3847f, 0.0715f)),
                new[] { 0f, .200f, .250f, .389f, .527f, .601f, .682f, .752f, .817f, .880f },
                new[] { 0f, .080f, .105f, .150f, .240f, .300f, .360f, .420f, .446f, .466f }),
            Mk23 = new LR2ReloadTiming(new Pose(new Vector3(-0.0292f, -0.0759f, -0.0661f), new Quaternion(0.4756f, -0.2015f, -0.5747f, 0.6348f)),
                new[] { 0f, .275f, .440f, .690f, .760f, .835f, .895f },
                new[] { 0f, .132f, .220f, .360f, .400f, .432f, .452f });

        /// <summary>The timing of a reload clip of the arms; null for a clip that has none (it runs at one speed up to the ammo).</summary>
        public static LR2ReloadTiming Of(string clip)
        {
            switch (clip)
            {
                case "C_AK12_ReloadEmpty": return Ak;            // AK-12, AK-74N, SVD
                case "C_FAL_ReloadEmpty": return Fal;
                case "C_Mk18_ReloadEmpty": return Mk18;
                case "C_Mk23Mod0_ReloadEmpty": return Mk23;
                default: return null;
            }
        }
    }

    /// <summary>
    /// 12-22: the way of the gun and the hands back to the ready pose after a reload. Kinemation fades a stopped clip; its curves jump
    /// to their end in the frame of the stop, so the left hand stood on the handguard at once (13 to 18 cm, 55 to 106 degrees in one
    /// frame), while the gun, caught in the push of the magazine at 500 to 760 degrees a second, stopped dead and began to turn again.
    /// Now the clip is taken out in one frame and nothing shows it: this class remembers what the hands and the gun did in the last two
    /// frames, goes on from that pose with that speed, and lets the difference to the ready pose die away. The gun swings home on a
    /// spring that goes a little too far; the left hand leaves the magazine, travels on an arc to the grip and gives the gun a small knock when
    /// it lands. It starts from whatever pose is there, so an interrupted reload goes the same way; with the magazine out of the gun the
    /// hand brings it home first. <see cref="LR2ReloadReturnJob"/> puts it on the skeleton.
    /// The start is the same thing the other way round. All reload clips begin in the ready pose, but the hand of a gun with a grip under the
    /// barrel stands elsewhere (AK-12: 8 cm and 121 degrees off), so it turned with 1300 degrees a second from the first frame on, and a fade
    /// multiplies the growing way of the hand: 9 m/s off the handguard of the MK18 where the clip has 5. So the clip comes in at once and the
    /// difference to the pose drawn before it dies away.
    /// The gun is kept in the space of the soldier, everything of the hands in the space of the gun.
    /// </summary>
    public sealed class LR2ReloadReturn
    {
        // ---- written by the gun on the main thread, before the animation graph runs
        /// <summary>A reload clip plays: what is drawn is remembered.</summary>
        public bool live;
        /// <summary>The frame, so that a second evaluation of the same frame moves nothing on.</summary>
        public int frame;
        /// <summary>One more for every clip that was taken out.</summary>
        public int cuts;
        /// <summary>One more for every clip that has come in, in the frame in which it has its full weight.</summary>
        public int starts;
        /// <summary>Seconds in which the hand first brings the magazine home; 0 = straight to the grip.</summary>
        public float homeSeconds;
        /// <summary>Where the hand is when it has done that (space of the gun).</summary>
        public Pose hold = Pose.identity;
        /// <summary>The trigger is held: the rest of the way goes faster.</summary>
        public bool hurry;
        /// <summary>How much faster: 2.8, or 1.6 with <c>-lr2NoReloadHurry</c>.</summary>
        public float HurryRate = 1.6f;
        /// <summary>How fast the way home goes without the trigger: faster than 1 when the reload ends before the hand would be there.</summary>
        public float pace = 1f;

        /// <summary>The bends of the finger joints as they were drawn last while a clip played (left hand, then right; kept by the layer).</summary>
        public Quaternion[] fingers;
        /// <summary>And where those joints sat in their parents.</summary>
        public Vector3[] knuckles;

        // ---- for checks
        /// <summary>Seconds since the clip went out, below 0 when nothing is on its way.</summary>
        public float Seconds => _on ? _t : -1f;
        /// <summary>Seconds the left hand needs to the grip.</summary>
        public float HandSeconds => _hand;
        /// <summary>Seconds of the way home, at a pace of 1, until the left hand is on the grip.</summary>
        public float SecondsLeft => _on ? Mathf.Max(0f, _home + _hand - _t) : 0f;

        private const float GunHz = 2.1f, GunDamping = 0.62f, GunDampingFar = 0.70f;     // home in 0.24 s, 2 to 3 degrees too far, still after half a second
        private const float Lead = 0.10f;                           // seconds in which the old pose lets go of the gun
        private const float Ahead = 0.030f, Dip = -0.016f, Shove = 0.20f;   // the hand that leaves pushes the gun out and down (m, s)
        private const float HandWay = 0.25f, ArcOut = 0.055f, ArcDown = 0.25f, Coast = 0.12f;
        private const float KnockDegrees = 0.7f, KnockHz = 6.5f, KnockDamping = 0.42f;
        private const float RightWay = 0.20f;
        private const float FarHand = 0.17f, FarTurn = 106f;        // a way as from the magazine of the AK to its handguard
        private const float StartHand = 0.18f, StartGun = 0.30f;    // seconds in which the pose before the clip lets go (the magazine leaves the gun after 0.23 to 0.35)

        private Pose _gun1, _gun2, _left1, _left2, _right1;         // the last two frames
        private Vector3 _elbowL1, _elbowR1;
        private float _dt1;
        private int _known, _seen = -1000, _cutsDone, _startsDone;

        private bool _on, _landed;
        private float _t, _rate, _hand, _home, _size, _far, _damping;
        private LR2Spring3 _turn, _move, _knock;                    // degrees in the gun's own axes; metres in the soldier's; degrees
        private Vector3 _turn0, _move0, _handSpeed;
        private Pose _leftFrom, _rightFrom;
        private Vector3 _elbowLFrom, _elbowRFrom;

        private bool _opening;                                      // the clip has just come in
        private float _openT, _openShare;
        private Gap _gunGap, _leftGap, _rightGap;
        private Vector3 _elbowLGap, _elbowRGap;

        /// <summary>Something is remembered or on its way: only then the layer has work.</summary>
        public bool Busy => live || _on || cuts != _cutsDone;
        /// <summary>How much of the old pose is left in the fingers of each hand (1 = all of it).</summary>
        public float LeftFingers { get; private set; }
        public float RightFingers { get; private set; }

        public void Clear()
        {
            live = _on = _opening = hurry = false;
            _known = 0;
            _cutsDone = cuts;
            _startsDone = starts;
            LeftFingers = RightFingers = 0f;
        }

        /// <summary>Once for each evaluation of the skeleton: takes the pose the animation has and gives back the one to draw.
        /// True while it differs.</summary>
        public bool Step(float dt, ref Pose gun, ref Pose left, ref Pose right, ref Vector3 elbowL, ref Vector3 elbowR)
        {
            int gap = frame - _seen;
            _seen = frame;
            if (gap < 0 || gap > 3) { _known = 0; _on = _opening = false; }     // the soldier was not drawn: what is remembered is old
            if (cuts != _cutsDone)
            {
                _cutsDone = cuts;
                _startsDone = starts;
                _on = _opening = false;
                if (_known > 0) Begin(Mathf.Clamp(dt, 0f, 1f / 30f), gun, left);
            }
            else if (starts != _startsDone)
            {
                _startsDone = starts;
                _on = false;
                _opening = live && _known > 0;
                if (_opening) Open(Mathf.Clamp(dt, 0f, 1f / 30f), gun, left, right, elbowL, elbowR);
            }
            else if (gap != 0 && dt > 0f)
            {
                if (_on) Advance(Mathf.Min(dt, 0.05f), gun.rotation);
                else if (_opening && (_openT += Mathf.Min(dt, 0.05f)) >= StartGun) _opening = false;
            }

            LeftFingers = RightFingers = 0f;
            if (_on) Draw(ref gun, ref left, ref right, ref elbowL, ref elbowR);
            else if (_opening) DrawStart(ref gun, ref left, ref right, ref elbowL, ref elbowR);
            if (!live && !_on) _known = 0;
            else if (gap != 0 && dt > 1e-4f)
            {
                _gun2 = _gun1; _left2 = _left1;
                _gun1 = gun; _left1 = left; _right1 = right; _elbowL1 = elbowL; _elbowR1 = elbowR;
                _dt1 = dt;
                if (_known < 2) _known++;
            }
            return _on || _opening;
        }

        /// <summary>How fast gun (space of the soldier) and left hand (space of the gun, turn in its own axes) moved in the last two frames.</summary>
        private void Speeds(out Vector3 way, out Vector3 spin, out Vector3 handWay, out Vector3 handSpin)
        {
            way = spin = handWay = handSpin = Vector3.zero;
            if (_known < 2) return;
            way = Vector3.ClampMagnitude((_gun1.position - _gun2.position) / _dt1, 1.2f);
            spin = Vector3.ClampMagnitude(Log(_gun1.rotation * Back(_gun2.rotation)) / _dt1, 7.5f);
            handWay = Vector3.ClampMagnitude((_left1.position - _left2.position) / _dt1, 2.5f);
            handSpin = Vector3.ClampMagnitude(Log(Back(_left2.rotation) * _left1.rotation) / _dt1, 12f);
        }

        /// <summary>The clip is in the arms with its full weight: what it changes at once is kept as a difference.</summary>
        private void Open(float dt, in Pose gun, in Pose left, in Pose right, Vector3 elbowL, Vector3 elbowR)
        {
            Speeds(out Vector3 way, out Vector3 spin, out Vector3 handWay, out Vector3 handSpin);
            _gunGap = new Gap(_gun1, gun, way, Exp(spin * Gap.Soon) * _gun1.rotation);
            _leftGap = new Gap(_left1, left, handWay, _left1.rotation * Exp(handSpin * Gap.Soon));
            _rightGap = new Gap(_right1, right, Vector3.zero, _right1.rotation);
            _elbowLGap = _elbowL1 - elbowL; _elbowRGap = _elbowR1 - elbowR;
            _openT = dt;
            _openShare = 1f;
        }

        private void DrawStart(ref Pose gun, ref Pose left, ref Pose right, ref Vector3 elbowL, ref Vector3 elbowR)
        {
            gun = _gunGap.On(gun, _openT, StartGun);
            left = _leftGap.On(left, _openT, StartHand);
            right = _rightGap.On(right, _openT, StartHand);
            float all = 1f - Reach(_openT / StartHand);
            elbowL += _elbowLGap * all;
            elbowR += _elbowRGap * all;
            LeftFingers = RightFingers = _openShare > 0f ? all / _openShare : 0f;       // of the bends drawn last, which had their share already
            _openShare = all;
        }

        private void Begin(float dt, in Pose gun, in Pose left)
        {
            Speeds(out Vector3 way, out Vector3 spin, out Vector3 handWay, out Vector3 handSpin);
            // the old pose in the axes of the new one, and how fast that changes
            const float probe = 1f / 120f;
            Quaternion back = Back(gun.rotation);
            Vector3 last = Log(back * _gun1.rotation) * Mathf.Rad2Deg;
            _turn.v = (Log(back * (Exp(spin * probe) * _gun1.rotation)) * Mathf.Rad2Deg - last) / probe;
            _turn.x = _turn0 = last + _turn.v * dt;
            _move.v = way;
            _move.x = _move0 = _gun1.position + way * dt - gun.position;
            _knock = default;
            float turned = _turn0.magnitude;
            _size = Mathf.Min(1f, turned / 40f);
            _damping = Mathf.Lerp(GunDamping, GunDampingFar, (turned - 30f) / 35f);      // the pistol comes from 65 degrees

            _leftFrom = new Pose(_left1.position + handWay * dt, (_left1.rotation * Exp(handSpin * dt)).normalized);
            _handSpeed = handWay;
            _rightFrom = _right1;
            _elbowLFrom = _elbowL1; _elbowRFrom = _elbowR1;

            _home = homeSeconds;
            Pose from = _home > 0f ? hold : _leftFrom;
            float metres = (from.position - left.position).magnitude;
            float degrees = Log(Back(left.rotation) * from.rotation).magnitude * Mathf.Rad2Deg;
            _far = Mathf.Max(metres / FarHand, degrees / FarTurn);
            _hand = Mathf.Clamp(HandWay * (0.6f + 0.4f * _far), 0.16f, 0.36f);
            _far = Mathf.Min(1f, Mathf.Max(metres / FarHand, degrees / 150f));

            _t = 0f;
            _rate = 1f;
            _landed = false;
            _on = true;
        }

        private void Advance(float dt, Quaternion gun)
        {
            _rate = Mathf.MoveTowards(_rate, hurry ? HurryRate : pace, dt * (HurryRate > 2f ? 40f : 8f));
            dt *= _rate;
            _t += dt;
            float let = 1f - Smooth(_t / Lead), push = Mathf.Sin(Mathf.PI * Mathf.Clamp01(_t / Shove));
            _turn.Step(_turn0 * let, GunHz, _damping, dt);
            _move.Step(_move0 * let + gun * new Vector3(0f, Dip, Ahead) * (push * push * _size), GunHz, _damping, dt);
            if (!_landed && _t >= _home + _hand * 0.92f)
            {
                _landed = true;
                _knock.Push(new Vector3(-1f, 0.3f, 0.9f) * (KnockDegrees * _far), KnockHz, KnockDamping);
            }
            _knock.Step(Vector3.zero, KnockHz, KnockDamping, dt);
            if (_t > _home + _hand && _t > 0.45f && _turn.x.sqrMagnitude < 0.0036f && _turn.v.sqrMagnitude < 1f && _move.x.sqrMagnitude < 1e-7f &&
                _knock.x.sqrMagnitude < 0.0009f) _on = false;
        }

        private void Draw(ref Pose gun, ref Pose left, ref Pose right, ref Vector3 elbowL, ref Vector3 elbowR)
        {
            gun.rotation = (gun.rotation * Exp((_turn.x + _knock.x) * Mathf.Deg2Rad)).normalized;
            gun.position += _move.x;

            float slip = 1f - Mathf.Clamp01(_t / Coast);
            Vector3 coast = _handSpeed * (_t * slip * slip);        // what is left of the hand's own speed
            if (_t < _home)
            {
                float a = Reach(_t / _home);
                left = new Pose(Vector3.LerpUnclamped(_leftFrom.position, hold.position, a) + coast, Turn(_leftFrom.rotation, hold.rotation, a));
                LeftFingers = 1f;
            }
            else
            {
                float u = Mathf.Clamp01((_t - _home) / _hand), a = Reach(u), arc = 16f * u * u * (1f - u) * (1f - u);
                Pose from = _home > 0f ? hold : _leftFrom;
                left = new Pose(Vector3.LerpUnclamped(from.position, left.position, a) + coast + new Vector3(-1f, -ArcDown, 0f) * (ArcOut * _far * arc),
                    Turn(from.rotation, left.rotation, a));
                LeftFingers = 1f - Reach((u - 0.15f) / 0.85f);      // they hold on while the hand starts to leave
            }
            float all = 1f - Reach(_t / (_home + _hand)), other = 1f - Reach(_t / RightWay);
            elbowL = Vector3.LerpUnclamped(elbowL, _elbowLFrom, all);
            elbowR = Vector3.LerpUnclamped(elbowR, _elbowRFrom, other);
            right = new Pose(Vector3.LerpUnclamped(right.position, _rightFrom.position, other), Turn(right.rotation, _rightFrom.rotation, other));
            RightFingers = other;
        }

        /// <summary>The difference between the pose drawn last and the one the animation has now; it dies away and keeps the speed it had.</summary>
        private struct Gap
        {
            public const float Soon = 1f / 120f;
            private readonly Vector3 _move, _way, _turn, _spin;     // metres, and radians in the axes of the new pose; each with its speed

            /// <param name="soon">The turn of the old pose <see cref="Soon"/> seconds later.</param>
            public Gap(in Pose old, in Pose now, Vector3 way, Quaternion soon)
            {
                Quaternion back = Back(now.rotation);
                _move = old.position - now.position;
                _way = way;
                _turn = Log(back * old.rotation);
                _spin = Vector3.ClampMagnitude((Log(back * soon) - _turn) / Soon, 12f);
            }

            public Pose On(in Pose now, float time, float over)
            {
                float u = Mathf.Clamp01(time / over), all = 1f - Reach(u), coast = time * (1f - u) * (1f - u);
                return new Pose(now.position + _move * all + _way * coast, (now.rotation * Exp(_turn * all + _spin * coast)).normalized);
            }
        }

        // ---- numbers (no call into the engine: this runs in the animation threads, and in the check outside the game)

        private static float Smooth(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }

        /// <summary>The way of a hand that reaches for something: starts and ends at rest, no jump in its push either.</summary>
        public static float Reach(float u) { u = Mathf.Clamp01(u); return u * u * u * (10f + u * (-15f + 6f * u)); }

        private static Quaternion Back(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        private static Quaternion Exp(Vector3 r)
        {
            float a = r.magnitude, s = a < 1e-5f ? 0.5f : Mathf.Sin(a * 0.5f) / a;
            return new Quaternion(r.x * s, r.y * s, r.z * s, Mathf.Cos(a * 0.5f));
        }

        private static Vector3 Log(Quaternion q)
        {
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            float v = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z), k = v < 1e-5f ? 2f : 2f * Mathf.Atan2(v, q.w) / v;
            return new Vector3(q.x * k, q.y * k, q.z * k);
        }

        /// <summary>From one turn to another on the shortest way.</summary>
        public static Quaternion Turn(Quaternion from, Quaternion to, float share) => (from * Exp(Log(Back(from) * to) * share)).normalized;
    }
}
