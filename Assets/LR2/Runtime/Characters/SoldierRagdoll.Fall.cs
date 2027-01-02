using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B290, part 1.1: how a body gives way. At a death every part used to get the same speed and to go limp in one step, so the legs
    /// of a runner stopped in the air. Now every part goes on with the speed it had in the last frames, and the muscles let go over
    /// about half a second: the trunk last, the legs early, the part that was hit at once. After a shot in the head hardly anything
    /// is held. Looks only: when a soldier dies, where the bullet pushes and what stops bullets is as before. Live play; automated
    /// runs only with <c>-lr2LivingFall</c>, off with <c>-lr2NoLivingFall</c>.
    /// </summary>
    public partial class SoldierRagdoll
    {
        private static bool? s_living;
        public static bool LivingFall => s_living ??= !LR2RunFlags.HasFlag("-lr2NoLivingFall") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2LivingFall"));

        // a held joint swings back about 2.8 times a second, damped at 70 %; weak enough for the 0.02 s step
        private const float Pull = 300f, Brake = 24f;
        private const float MostSpeed = 6f, MostTurn = 14f;      // of a part against the body, m/s and rad/s
        private const float MostYaw = 4f;                        // rad/s of his own turn: a flick of the mouse does not whirl a body round

        private struct Part
        {
            public Vector3 at;                   // in the space of the soldier
            public Quaternion turn;
            public Vector3 speed, spin;          // along the axes of the world
            public Rigidbody holds;              // the part it hangs on
            public Quaternion held;              // how it sat on that part at the death
            public float tone;                   // share of the pull, 0 = limp
        }
        private Part[] _parts;
        private bool _seen;
        private Quaternion _facing;              // of the soldier when the parts were measured
        private float _toneFor, _toneSince;

        // Realism (owner 12-26): a rifle bullet carries 4 to 8 Ns, so a man who is shot does not fly: his legs give way and he goes
        // down where he is, each death a little differently, arms and gun staying close. A blast still throws. Looks only.
        private static bool? s_real;
        public static bool RealFall => LivingFall && (s_real ??= !LR2RunFlags.HasFlag("-lr2NoRealFall"));

        private const float MostPush = 24f, MostHeadPush = 11f;    // Ns: above the real figure, so that the side it came from is seen
        private const float GuardSeconds = 1.6f;                   // while the fall lasts no part runs away from the body
        private float _guard, _buckle;
        private float _guardFor = GuardSeconds, _armsFor = 0.6f;   // where things weigh less a fall lasts longer, and so does this
        private bool _armsHome;                                    // the arms come to the trunk, whichever way that lies
        /// <summary>How many times longer a fall takes here than on Earth (1 there).</summary>
        private static float Slower
        {
            get { float share = Mathf.Clamp(-Physics.gravity.y / 9.81f, 0.05f, 1f); return share > 0.9f ? 1f : 1f / Mathf.Sqrt(share); }
        }
        private int _buckles;                                      // 1 left leg, 2 right, 3 both
        private int _lateLeg;                                      // the leg that holds a moment longer
        private float _lateFor;                                    // it holds until this much of _buckle is left
        private System.Random _dice;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetLiving() { s_living = null; s_real = null; }
        /// <summary>For a comparison in one run; null: what the command line says.</summary>
        internal static void Test(bool? on) => s_living = on;

        // the speed of every part from the poses of the last frames: bodies moved by the animation have none of their own
        private void LateUpdate()
        {
            if (IsActive || !LivingFall || bones == null || bones.Count == 0) return;
            float dt = Time.deltaTime;
            if (dt < 1e-4f) return;
            if (_parts == null || _parts.Length != bones.Count) { _parts = new Part[bones.Count]; _seen = false; }
            Quaternion facing = transform.rotation, back = Quaternion.Inverse(facing);
            Vector3 root = transform.position;
            float own = _seen ? Axis(facing * Quaternion.Inverse(_facing)).y / dt : 0f, flick = Mathf.Max(0f, Mathf.Abs(own) - MostYaw);
            for (int i = 0; i < _parts.Length; i++)
            {
                var b = bones[i];
                if (b == null || b.body == null) continue;
                b.body.transform.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
                at -= root;
                ref Part p = ref _parts[i];
                if (_seen)
                {
                    Vector3 spin = Axis(turn * Quaternion.Inverse(_facing * p.turn)) / dt, speed = (at - _facing * p.at) / dt;
                    if (flick > 0f && spin.y * own > 0f)
                    {
                        float over = Mathf.Min(flick, Mathf.Max(0f, Mathf.Abs(spin.y) - MostYaw)) * Mathf.Sign(own);
                        spin.y -= over;
                        speed -= Vector3.Cross(new Vector3(0f, over, 0f), at);
                    }
                    p.speed = Vector3.Lerp(p.speed, Vector3.ClampMagnitude(speed, MostSpeed), 0.5f);
                    p.spin = Vector3.Lerp(p.spin, Vector3.ClampMagnitude(spin, MostTurn), 0.5f);
                }
                else p.speed = p.spin = Vector3.zero;
                p.at = back * at;
                p.turn = back * turn;
            }
            _facing = facing;
            _seen = true;
        }

        /// <summary>A turn as axis times angle in radians, the short way round.</summary>
        private static Vector3 Axis(Quaternion q)
        {
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            Vector3 v = new Vector3(q.x, q.y, q.z);
            float s = v.magnitude;
            return s < 1e-5f ? v * 2f : v * (2f * Mathf.Atan2(s, q.w) / s);
        }

        /// <summary>The body falls from the pose that was drawn last: a frag or a fire kills after the frame has put the clip's legs back. After a bullet it changes nothing.</summary>
        public void BackToDrawn()
        {
            if (IsActive || !LivingFall || !_seen || _parts == null || _parts.Length != bones.Count) return;
            transform.GetPositionAndRotation(out Vector3 root, out Quaternion facing);
            for (int i = 0; i < _parts.Length; i++)          // the list has every part behind the one it hangs on
            {
                var b = bones[i];
                if (b != null && b.body != null) b.body.transform.SetPositionAndRotation(root + facing * _parts[i].at, facing * _parts[i].turn);
            }
        }

        /// <summary>After the bodies are free and have the speed of the soldier, before the push of the bullet.</summary>
        private void BeginFall(DamageInfo info, Rigidbody struck)
        {
            _toneFor = _guard = _buckle = _armHold = 0f;
            if (!LivingFall || _parts == null || _parts.Length != bones.Count) return;
            bool real = RealFall && info.type != DamageType.Explosion;
            bool head = info.zone == HitZone.Head || info.zone == HitZone.Neck;
            float all = head ? 0.12f : info.type == DamageType.Explosion ? 0.35f : 1f;
            _toneFor = head ? 0.2f : 0.35f + 0.25f * Mathf.Repeat(transform.position.x * 7.31f + transform.position.z * 3.17f, 1f);
            if (real) _toneFor = head ? 0.12f : 0.3f + 0.2f * Mathf.Repeat(transform.position.x * 7.31f + transform.position.z * 3.17f, 1f);
            _toneSince = 0f;
            for (int i = 0; i < _parts.Length; i++)
            {
                var b = bones[i];
                if (b == null || b.body == null) continue;
                ref Part p = ref _parts[i];
                if (_seen)
                {
                    // measured at the joint; a body wants the speed of its middle
                    Vector3 own = p.speed + Vector3.Cross(p.spin, b.body.worldCenterOfMass - b.body.position);
                    b.body.linearVelocity += real ? Vector3.ClampMagnitude(own, 2f) : own;
                    b.body.angularVelocity = real ? Vector3.ClampMagnitude(p.spin, 5f) : p.spin;
                }
                var joint = b.body.GetComponent<Joint>();
                p.holds = joint != null ? joint.connectedBody : null;
                if (p.holds == null) continue;
                p.held = Quaternion.Inverse(p.holds.rotation) * b.body.rotation;
                var hit = b.collider != null ? b.collider.GetComponent<Hitbox>() : null;
                HitZone zone = hit != null ? hit.Zone : HitZone.Generic;
                p.tone = all * (zone == HitZone.Leg ? real ? 0.04f : 0.3f : zone == HitZone.Arm ? 0.55f : zone == HitZone.Head ? 0.7f : 1f);
                // what was hit lets go, and with it what hangs on it
                if (struck != null && (b.body == struck || b.body.transform.IsChildOf(struck.transform)) && (zone == HitZone.Leg || zone == HitZone.Arm)) p.tone *= 0.1f;
            }
            if (real) BeginCollapse(info, head);
        }

        private Rigidbody Trunk(HitZone zone)
        {
            foreach (var b in bones)
                if (b != null && b.body != null && b.collider != null && b.collider.TryGetComponent(out Hitbox box) && box.Zone == zone) return b.body;
            return null;
        }

        /// <summary>The push of the round at its true size, shared between the spot it hit and the hips.</summary>
        private void Momentum(DamageInfo info, RagdollBone struck, bool aimed)
        {
            bool head = info.zone == HitZone.Head || info.zone == HitZone.Neck;
            Vector3 push = info.direction.normalized * Mathf.Min(head ? MostHeadPush : MostPush, Mathf.Max(info.force, 25f) * 0.25f);
            Vector3 at = info.point;
            if (aimed && struck.collider != null && (struck.collider.ClosestPoint(at) - at).sqrMagnitude > 0.05f * 0.05f) at = struck.body.worldCenterOfMass;
            struck.body.AddForceAtPosition(push * (head ? 0.7f : 0.45f), at, ForceMode.Impulse);
            var trunk = Trunk(HitZone.UpperTorso);
            var hips = Trunk(HitZone.LowerTorso);
            if (trunk != null) trunk.AddForce(push * (head ? 0.15f : 0.3f), ForceMode.Impulse);
            if (hips != null) hips.AddForce(push * (head ? 0.15f : 0.25f), ForceMode.Impulse);
        }

        /// <summary>Which way he goes down: knees under him, back onto his seat, over one leg, or turning. From where the round came and
        /// from dice of its own.</summary>
        private void BeginCollapse(DamageInfo info, bool head)
        {
            Guard(false, head ? 0.45f : 1f, info);
            var hips = Trunk(HitZone.LowerTorso);
            var chest = Trunk(HitZone.UpperTorso);
            if (hips == null || chest == null) return;
            Vector3 ahead = transform.forward, right = transform.right;
            float from = Vector3.Dot(info.direction.normalized, ahead);
            bool runs = Vector3.ProjectOnPlane(hips.linearVelocity, Vector3.up).magnitude > 2f;
            int kind = runs ? 0 : from < -0.4f ? 1 + _dice.Next(3) : from > 0.4f ? (_dice.Next(3) == 0 ? 3 : 0) : new[] { 2, 3, 0 }[_dice.Next(3)];
            float side = _dice.Next(2) == 0 ? -1f : 1f, some = 0.8f + 0.4f * (float)_dice.NextDouble();
            _buckles = 3;
            _buckle = 0.35f;
            _lateLeg = _armsIn ? 1 + _dice.Next(2) : 0;              // no two knees give way in the same moment
            _lateFor = Dice(0.02f, 0.14f);
            switch (kind)
            {
                case 0:     // the knees go first, the trunk follows over them
                    hips.linearVelocity += ahead * (0.25f * some);
                    chest.linearVelocity += ahead * (0.7f * some) + right * (0.3f * side);
                    if (runs && _armsIn) chest.angularVelocity += Vector3.up * (side * Dice(0.3f, 2.2f));      // a runner goes down over one shoulder
                    break;
                case 1:     // back and down onto his seat
                    hips.linearVelocity -= ahead * (0.8f * some);
                    chest.linearVelocity -= ahead * (0.45f * some);
                    _buckle = 0.22f;
                    break;
                case 2:     // one leg lets go and he crumples over it
                    _buckles = side < 0f ? 1 : 2;
                    hips.linearVelocity += right * (side * 0.65f * some);
                    chest.linearVelocity += right * (side * 0.4f * some);
                    break;
                default:    // turned round as he drops
                    chest.angularVelocity += Vector3.up * (side * 3.2f * some);
                    hips.angularVelocity += Vector3.up * (side * 1.2f);
                    hips.linearVelocity += right * (side * 0.2f);
                    break;
            }
            if (head) _buckle = 0.2f;
            _lateFor = _buckle - _lateFor;
            foreach (var b in bones)
            {
                if (b == null || b.body == null) continue;
                b.body.maxDepenetrationVelocity = 1.2f;              // a part caught in the floor is not fired out of it
            }
        }

        /// <summary>From now on no part runs away from the body and the arms come down, for as long as the fall lasts here. A man let go
        /// by an execution has his arms out from the last pose, often level with the ground: they come home for the whole of it.</summary>
        private void Guard(bool fromExecution, float strong = 1f, DamageInfo info = default)
        {
            float slower = Slower;
            var sc = GetComponent<SoldierController>();
            _armsIn = s_armsIn && !(sc != null && (sc.IsLocalPlayer || sc.IsViewedFirstPerson));
            _guardFor = _guard = GuardSeconds * slower;
            _armsHome = fromExecution || slower > 1f || _armsIn;
            _dice ??= new System.Random(LR2.Weapons.LR2Noise.Dice(GetHashCode(), 523));
            if (_armsHome) ArmWays(strong, info);
            _lainFor = 0f;
            _armHold = _armsIn ? ArmHoldSeconds * slower : 0f;
            _armsFor = _armsHome ? _guardFor : 0.6f;
            if (_armsHome) Shoulders(true);
        }

        // 01-01: a dead man on Earth still lay there with an arm 90 to 130 degrees out. What pulled at the arms was far too weak to move an arm
        // that weighs 4 kg, and ordinary deaths did not pull at all. Now each arm goes to a place of its own, chosen anew for every fall: along
        // the body, across the belly, a hand to the wound, a little out. As strong as a dying man's arm at first, then only its weight.
        // -lr2NoArmsIn: as before.
        private static readonly bool s_armsIn = !LR2RunFlags.HasFlag("-lr2NoArmsIn");
        // not for the man whose eyes are watched: his arms pulled across the chest brought the straps of his own vest before the eye
        private bool _armsIn;
        private struct ArmWay { public Rigidbody upper, lower; public Vector3 way; public float inertia, side; }
        private readonly ArmWay[] _armWays = new ArmWay[2];
        private int _armCount;
        private const float ArmMost = 16f;            // Nm

        private float Dice(float a, float b) => Mathf.Lerp(a, b, (float)_dice.NextDouble());

        private void ArmWays(float strong, DamageInfo info)
        {
            _armCount = 0;
            _thighOne = _thighTwo = null;
            var chest = Trunk(HitZone.UpperTorso);
            var hips = Trunk(HitZone.LowerTorso);
            if (chest == null || hips == null) return;
            var anim = GetComponent<Animator>();
            Transform leftArm = anim != null ? LR2Bones.Get(anim, HumanBodyBones.LeftUpperArm) : null;
            bool front = info.type != DamageType.Explosion && info.direction.sqrMagnitude > 0.01f && Vector3.Dot(info.direction.normalized, transform.forward) < -0.3f;
            int clutch = front && _dice.Next(3) != 0 ? _dice.Next(2) : -1;
            foreach (var b in bones)
            {
                if (b?.body == null || !b.body.TryGetComponent(out Joint hip) || hip.connectedBody != hips || b.body == chest) continue;
                if (b.collider == null || !b.collider.TryGetComponent(out Hitbox leg) || leg.Zone != HitZone.Leg) continue;
                if (_thighOne == null) _thighOne = b.body; else if (_thighTwo == null) _thighTwo = b.body;
            }
            foreach (var b in bones)
            {
                if (b?.body == null || _armCount > 1 || !b.body.TryGetComponent(out Joint joint) || joint.connectedBody != chest) continue;
                if (b.collider == null || !b.collider.TryGetComponent(out Hitbox box) || box.Zone != HitZone.Arm) continue;
                var arm = new ArmWay { upper = b.body, side = b.body.transform == leftArm ? -1f : 1f };
                arm.inertia = b.body.mass * 0.02f;
                foreach (var c in bones)
                    if (c?.body != null && c.body != b.body && c.body.TryGetComponent(out Joint under) && under.connectedBody == b.body)
                    {
                        arm.lower = c.body;
                        arm.inertia += c.body.mass * (c.body.worldCenterOfMass - b.body.position).sqrMagnitude;
                    }
                // x outward, y down the trunk, z to the front of him
                int kind = _armCount == clutch ? 3 : _dice.Next(3);
                arm.way = kind switch
                {
                    0 => new Vector3(Dice(0.25f, 0.5f), 1f, Dice(-0.1f, 0.25f)),          // along the body
                    1 => new Vector3(Dice(0.6f, 1.0f), 1f, Dice(-0.1f, 0.3f)),            // a little out
                    2 => new Vector3(Dice(-0.1f, 0.15f), 1f, Dice(0.4f, 0.7f)),           // over the belly
                    _ => new Vector3(Dice(-0.25f, 0f), 1f, Dice(0.7f, 1.0f)),             // the hand to the wound
                };
                arm.way = arm.way.normalized * strong;
                _armWays[_armCount++] = arm;
            }
        }

        private void TrunkAxes(Rigidbody chest, Rigidbody hips, out Vector3 down, out Vector3 right, out Vector3 front)
        {
            down = (hips.worldCenterOfMass - chest.worldCenterOfMass).normalized;
            Vector3 across = Vector3.zero;
            if (_armCount == 2) across = (_armWays[1].upper.position - _armWays[0].upper.position) * _armWays[1].side;
            if (across.sqrMagnitude < 1e-4f) across = transform.right;
            right = Vector3.ProjectOnPlane(across, down).normalized;
            front = Vector3.Cross(right, -down);
        }

        /// <summary>Both arms toward their places, by the trunk they hang on; <paramref name="left"/>: how much of the strength is left.</summary>
        private void PullArms(Rigidbody chest, Rigidbody hips, float left)
        {
            if (left <= 0f || _armCount == 0) return;
            TrunkAxes(chest, hips, out Vector3 down, out Vector3 right, out Vector3 front);
            for (int i = 0; i < _armCount; i++)
            {
                ref ArmWay arm = ref _armWays[i];
                if (arm.upper == null) continue;
                float strong = arm.way.magnitude * left;
                Vector3 to = (down * arm.way.y + right * (arm.way.x * arm.side) + front * arm.way.z).normalized;
                to = (to + Vector3.down * 0.25f).normalized;            // and always a little by its own weight
                Vector3 elbow = arm.lower != null ? arm.lower.position : arm.upper.worldCenterOfMass;
                Vector3 limb = (elbow - arm.upper.position).normalized, turn = Vector3.Cross(limb, to);
                float off = Mathf.Atan2(turn.magnitude, Vector3.Dot(limb, to));
                if (turn.sqrMagnitude < 1e-6f) continue;
                // two swings a second, damped so that he does not wave
                Vector3 pull = turn.normalized * (off * 130f) - (arm.upper.angularVelocity - chest.angularVelocity) * 17f;
                pull = Vector3.ClampMagnitude(pull * arm.inertia, ArmMost) * strong;
                arm.upper.AddTorque(pull);
                chest.AddTorque(-pull);
            }
        }

        // who folds up slowly lies only after two seconds. The hold ended at 1.6: his arms hung straight down just then, and as the trunk
        // came down level they stood out from it. So it lasts until he lies, and half a second of lying more
        private const float ArmHoldSeconds = 3.5f, ArmLetGo = 0.4f;
        private float _armHold;

        private void HoldArms(float dt)
        {
            if (_armHold <= 0f) return;
            _armHold -= dt;
            var hips = Trunk(HitZone.LowerTorso);
            var chest = Trunk(HitZone.UpperTorso);
            if (hips == null || chest == null) return;
            if (_guard <= 0f) Lain(hips, chest, dt);
            if (_lainFor > 0.5f) _armHold = Mathf.Min(_armHold, ArmLetGo);
            PullArms(chest, hips, Mathf.Clamp01(_armHold / ArmLetGo) * (_lainFor > 0f ? 0.6f : _guard > 0f ? 1f : 0.8f));
        }

        private void Lain(Rigidbody hips, Rigidbody chest, float dt) =>
            _lainFor = Lies(hips, chest) && hips.linearVelocity.sqrMagnitude < 0.09f && chest.linearVelocity.sqrMagnitude < 0.09f ? _lainFor + dt : 0f;

        private Rigidbody _thighOne, _thighTwo;
        private const float LegsApart = 62f, LegMost = 90f, LegInertia = 1.6f;            // degrees, Nm, kg m2 of a whole leg about the hip

        /// <summary>A man shot while he was getting down came to rest in the splits, one leg ahead and one behind. Thighs further apart
        /// than a dead man's lie are drawn together.</summary>
        private void PullLegs(float left)
        {
            if (left <= 0f || _thighOne == null || _thighTwo == null) return;
            Vector3 one = (_thighOne.worldCenterOfMass - _thighOne.position).normalized, two = (_thighTwo.worldCenterOfMass - _thighTwo.position).normalized;
            Vector3 axis = Vector3.Cross(one, two);
            float off = Mathf.Atan2(axis.magnitude, Vector3.Dot(one, two)) - LegsApart * Mathf.Deg2Rad;
            if (off <= 0f || axis.sqrMagnitude < 1e-6f) return;
            axis.Normalize();
            float opens = Vector3.Dot(_thighTwo.angularVelocity - _thighOne.angularVelocity, axis);
            Vector3 pull = axis * (Mathf.Clamp((off * 90f + opens * 13f) * LegInertia, 0f, LegMost) * left);
            _thighOne.AddTorque(pull);
            _thighTwo.AddTorque(-pull);
        }

        // the joint counts from the arm held out level, and its twist runs across the arm: an arm along the body is a quarter turn away from there.
        // With 75 degrees of swing and 40 of twist it lay outside its own limits and was thrown out again as soon as nothing held it (-lr2NoArmsIn: 75)
        private static readonly float s_shoulderRoom = LR2RunFlags.Number("-lr2ShoulderRoom", s_armsIn ? 140f : 75f);
        private readonly List<(CharacterJoint joint, SoftJointLimit one, SoftJointLimit two, SoftJointLimit low, SoftJointLimit high)> _shoulders = new();

        /// <summary>The shoulder's joint was measured from arms held out and lets them no more than 30 degrees down from there: whatever
        /// pulled at them, a body lay there like a cross. For these falls it gets the room of a real one.</summary>
        private void Shoulders(bool free)
        {
            if (!free)
            {
                foreach (var s in _shoulders) if (s.joint != null) { s.joint.swing1Limit = s.one; s.joint.swing2Limit = s.two; s.joint.lowTwistLimit = s.low; s.joint.highTwistLimit = s.high; }
                _shoulders.Clear();
                return;
            }
            var chest = Trunk(HitZone.UpperTorso);
            if (chest == null || _shoulders.Count > 0) return;
            float room = _armsIn || !s_armsIn ? s_shoulderRoom : 75f;
            foreach (var b in bones)
            {
                if (b?.body == null || !b.body.TryGetComponent(out CharacterJoint joint) || joint.connectedBody != chest) continue;
                _shoulders.Add((joint, joint.swing1Limit, joint.swing2Limit, joint.lowTwistLimit, joint.highTwistLimit));
                joint.swing1Limit = new SoftJointLimit { limit = Mathf.Max(room, joint.swing1Limit.limit) };
                joint.swing2Limit = new SoftJointLimit { limit = Mathf.Max(room, joint.swing2Limit.limit) };
                if (!_armsIn) continue;
                joint.lowTwistLimit = new SoftJointLimit { limit = Mathf.Min(-room, joint.lowTwistLimit.limit) };
                joint.highTwistLimit = new SoftJointLimit { limit = Mathf.Max(room, joint.highTwistLimit.limit) };
            }
        }

        /// <summary>Knees fold, and nothing flails: every part keeps near the speed of the hips.</summary>
        private void Collapse(float dt)
        {
            _guard -= dt;
            var hips = Trunk(HitZone.LowerTorso);
            if (hips == null) return;
            Vector3 right = transform.right;
            if (_buckle > 0f)
            {
                _buckle -= dt;
                Vector3 mid = hips.worldCenterOfMass;
                foreach (var b in bones)
                {
                    if (b == null || b.body == null || b.collider == null || !b.collider.TryGetComponent(out Hitbox box) || box.Zone != HitZone.Leg) continue;
                    var joint = b.body.GetComponent<Joint>();
                    if (joint == null) continue;
                    int leg = Vector3.Dot(b.body.worldCenterOfMass - mid, right) < 0f ? 1 : 2;
                    if ((_buckles & leg) == 0 || (leg == _lateLeg && _buckle > _lateFor)) continue;
                    // a thigh hangs on the hips and swings its knee forward, a shin swings its foot back
                    bool thigh = joint.connectedBody == hips;
                    b.body.AddTorque(right * (thigh ? -16f : 30f), ForceMode.Acceleration);
                }
            }
            Vector3 home = Vector3.down;
            Rigidbody trunk = null;
            if (_armsHome)
            {
                trunk = Trunk(HitZone.UpperTorso);
                if (trunk != null) home = (Vector3.down * 0.35f + (hips.worldCenterOfMass - trunk.worldCenterOfMass).normalized).normalized;
            }
            if (_armsIn) PullLegs(Mathf.Clamp01(_guard / (0.3f * _guardFor)));
            if (trunk != null)
            {
                // he lies: the arms have a moment to come home, then all of him comes to rest (Settle)
                Lain(hips, trunk, dt);
                if (_lainFor > 0.5f) _guard = _armsIn ? Mathf.Min(_guard, 0.25f * _guardFor) - 2f * dt : 0f;      // the hold fades, it does not snap
            }
            Vector3 with = hips.linearVelocity;
            if (with.y > 0.6f) { with.y = 0.6f; hips.linearVelocity = with; }
            foreach (var b in bones)
            {
                if (b == null || b.body == null || b.body == hips) continue;
                bool arm = b.collider != null && b.collider.TryGetComponent(out Hitbox box) && box.Zone == HitZone.Arm;
                Vector3 rel = b.body.linearVelocity - with;
                float most = arm ? 1.8f : 2.8f;
                if (rel.sqrMagnitude > most * most) b.body.linearVelocity = with + Vector3.ClampMagnitude(rel, most);
                Vector3 spin = b.body.angularVelocity;
                float turn = arm ? 5f : 7f;
                if (spin.sqrMagnitude > turn * turn) b.body.angularVelocity = Vector3.ClampMagnitude(spin, turn);
                if (!arm || _guard < _guardFor - _armsFor) continue;
                // nobody is flung about by his arms: they come down to his sides while he drops
                Vector3 limb = (b.collider.bounds.center - b.body.position).normalized;
                if (!_armsHome || trunk == null)
                {
                    b.body.AddTorque(Vector3.Cross(limb, Vector3.down) * 24f - b.body.angularVelocity * 4f, ForceMode.Acceleration);
                    continue;
                }
                if (_armsIn) continue;
                // what the shoulder pulls with pulls at the trunk as well: with nothing to push off from, a man who weighs little was
                // rolled about the ground by his own arms
                float fade = Mathf.Clamp01(_guard / (0.4f * _guardFor)), heavy = Mathf.Max(b.body.inertiaTensor.x, b.body.inertiaTensor.y, b.body.inertiaTensor.z);
                Vector3 pull = (Vector3.Cross(limb, home) * 55f - (b.body.angularVelocity - trunk.angularVelocity) * 7f) * (fade * heavy);
                b.body.AddTorque(pull);
                trunk.AddTorque(-pull);
            }
        }

        private float _liesFor, _lainFor;
        private bool _stilled;
        private Vector2[] _ownDamp;              // of each part before it was stilled: the most it may turn, its damping

        /// <summary>A dead man lay there and waved: an arm caught between the limit of its joint and the ground was thrown back and forth
        /// for as long as anybody looked. Once the fall is over and the trunk lies still, the limbs come to rest as well. Whatever
        /// moves the trunk again (a blast) sets them free.</summary>
        private void Settle(float dt)
        {
            var hips = Trunk(HitZone.LowerTorso);
            var chest = Trunk(HitZone.UpperTorso);
            if (hips == null || chest == null) return;
            float most = Mathf.Max(hips.linearVelocity.magnitude, chest.linearVelocity.magnitude);
            if (most > 0.7f) { _liesFor = 0f; LetMove(); return; }
            if (!_stilled && (most > 0.25f || !Lies(hips, chest))) { _liesFor = 0f; return; }
            _liesFor += dt;
            if (_liesFor < 0.25f) return;
            if (!_stilled)
            {
                _stilled = true;
                if (_ownDamp == null || _ownDamp.Length != bones.Count) _ownDamp = new Vector2[bones.Count];
                for (int i = 0; i < bones.Count; i++)
                    if (bones[i]?.body != null) _ownDamp[i] = new Vector2(bones[i].body.maxAngularVelocity, bones[i].body.angularDamping);
            }
            // what still swings comes down in its own weight, slower and slower
            float turn = _armsHome ? Mathf.Lerp(1.5f, 0.1f, (_liesFor - 0.25f) / 0.9f) : Mathf.Lerp(3f, 0.15f, (_liesFor - 0.25f) / 1.5f);
            if (_liesFor > 2.2f) return;
            for (int i = 0; i < bones.Count; i++)
            {
                var body = bones[i]?.body;
                if (body == null || body == hips || body == chest) continue;
                body.maxAngularVelocity = Mathf.Min(_ownDamp[i].x, turn);
                body.angularDamping = Mathf.Max(_ownDamp[i].y, 6f);
            }
        }

        /// <summary>He is down: neither on his knees nor on his head, where a slow fall stands still for a moment (on the moon for a second).</summary>
        private bool Lies(Rigidbody hips, Rigidbody chest)
        {
            float low = float.MaxValue;
            foreach (var b in bones) if (b?.body != null) low = Mathf.Min(low, b.body.worldCenterOfMass.y);
            return hips.worldCenterOfMass.y - low < 0.3f && chest.worldCenterOfMass.y - low < 0.4f;
        }

        private void LetMove()
        {
            if (!_stilled) return;
            _stilled = false;
            for (int i = 0; i < bones.Count && i < _ownDamp.Length; i++)
            {
                var body = bones[i]?.body;
                if (body == null) continue;
                body.maxAngularVelocity = _ownDamp[i].x;
                body.angularDamping = _ownDamp[i].y;
            }
        }

        private void FixedUpdate()
        {
            if (IsActive && _guard > 0f) Collapse(Time.fixedDeltaTime);
            else if (IsActive && RealFall) Settle(Time.fixedDeltaTime);
            if (IsActive) HoldArms(Time.fixedDeltaTime);
            if (!IsActive || _toneFor <= 0f || _parts == null) return;
            _toneSince += Time.fixedDeltaTime;
            float left = 1f - _toneSince / _toneFor;
            if (left <= 0f) { _toneFor = 0f; return; }
            left *= left;
            for (int i = 0; i < _parts.Length && i < bones.Count; i++)
            {
                ref Part p = ref _parts[i];
                var body = bones[i]?.body;
                if (body == null || p.holds == null || p.tone <= 0f) continue;
                Vector3 off = Axis(p.holds.rotation * p.held * Quaternion.Inverse(body.rotation));
                Vector3 pull = (off * Pull - (body.angularVelocity - p.holds.angularVelocity) * Brake) * (p.tone * left);
                // muscles pull at both ends: what turns the part turns the one it hangs on the other way
                Quaternion axes = body.rotation * body.inertiaTensorRotation;
                Vector3 torque = axes * Vector3.Scale(body.inertiaTensor, Quaternion.Inverse(axes) * pull);
                body.AddTorque(torque);
                p.holds.AddTorque(-torque);
            }
        }
    }
}
