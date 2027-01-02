using System.IO;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// Realism pass on the body motion of the other soldiers (owner 12-26: "turn all graphical and motion elements in the game
    /// more real"): breathing, weight shifts and glances of a man who waits, a stance of his own, upright knees, arms and gun that
    /// swing with inertia, a low ready when there is nothing to shoot at, the cheek on the stock when aiming, a visible answer to a
    /// hit, and an arm that throws and stabs.
    /// <para>
    /// For the eye only. It works on the visible skeleton and the drawn gun after <see cref="GenericBoneMirror"/> has set them, and
    /// <see cref="PutBack"/> gives every one of them its own pose back before the first script of the next frame reads it
    /// (<see cref="Combatant.FrameStart"/>, order -200). The hit boxes (Kinemation's driver), the muzzle, the eye, the aim and what
    /// bots see are therefore the same numbers with it and without it. Its random numbers are its own.
    /// </para>
    /// The man seen through his own eyes is posed too, unseen, for the pose log.
    /// Live play (and <c>-lr2BodyMotion</c>); <c>-lr2NoBodyLife</c> turns all of it off, <c>-lr2NoLowReady</c>,
    /// <c>-lr2NoUprightLegs</c>, <c>-lr2NoIdleLife</c>, <c>-lr2NoHitShow</c>, <c>-lr2NoGestures</c> one part each.
    /// <para>
    /// B422: a man who fights for his life stands low and braced. It goes by his <see cref="LR2Stress"/> (drawn only as well);
    /// <c>-lr2NoBodyGrit</c> (or <c>-lr2NoStress</c>) is the calm body of before. B421: <c>-lr2NoBodyFix</c> brings the old jumps back.
    /// What can be seen from across a street is arms, gun and shoulders, not centimetres of hips: the flinch from a near round, the
    /// stagger from a hit, the weight of the gun over a start and a stop, the slap of a magazine and the look up from it, the hunch
    /// of a man close to the end. <c>-lr2NoFightAct</c> is without these.
    /// </para>
    /// </summary>
    public sealed partial class LR2BodyLife
    {
        private static int s_on = -1;
        private static bool s_ready, s_upright, s_idle, s_hits, s_gestures, s_recover, s_keep, s_reload, s_raw, s_raise, s_regrip, s_climb, s_grit, s_fix, s_act;
        private static StreamWriter s_trace;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_on = -1;
            System.Array.Clear(s_shotReach, 0, s_shotReach.Length);
            s_shotNext = 0;
            s_holds.Clear();
            s_trace?.Dispose();
            s_trace = null;
        }

        private static void ReadFlags()
        {
            if (s_on >= 0) return;
            s_on = LR2BodyMotion.Enabled && !LR2RunFlags.HasFlag("-lr2NoBodyLife") ? 1 : 0;
            s_ready = !LR2RunFlags.HasFlag("-lr2NoLowReady");
            s_upright = !LR2RunFlags.HasFlag("-lr2NoUprightLegs");
            s_idle = !LR2RunFlags.HasFlag("-lr2NoIdleLife");
            s_hits = !LR2RunFlags.HasFlag("-lr2NoHitShow");
            s_gestures = !LR2RunFlags.HasFlag("-lr2NoGestures");
            s_recover = !LR2RunFlags.HasFlag("-lr2NoKnifeRecover");
            s_keep = !LR2RunFlags.HasFlag("-lr2NoViewKeep");
            s_reload = !LR2RunFlags.HasFlag("-lr2NoReloadHold");
            s_raise = !LR2RunFlags.HasFlag("-lr2NoKnifeRaise");
            s_regrip = !LR2RunFlags.HasFlag("-lr2NoRegrip");
            s_climb = !LR2RunFlags.HasFlag("-lr2NoClimbBody");
            s_grit = LR2Stress.Enabled && !LR2RunFlags.HasFlag("-lr2NoBodyGrit");
            s_fix = !LR2RunFlags.HasFlag("-lr2NoBodyFix");
            s_act = s_grit && !LR2RunFlags.HasFlag("-lr2NoFightAct");
            // the proof that play does not see any of this: what play reads at the start of a frame, one line a soldier
            string path = LR2RunFlags.Text("-lr2BodyTrace", null);
            if (path != null && s_trace == null) s_trace = new StreamWriter(path) { AutoFlush = true };
            s_raw = s_trace != null && LR2RunFlags.HasFlag("-lr2BodyTraceRaw");
        }

        private const float ReadyAfter = 2.6f, LowerSeconds = 0.55f, RaiseSeconds = 0.14f;
        private const float ReadyPitch = 31f, ReadyYaw = 13f;          // muzzle down and across toward the free side
        private const float KneeStraight = 0.993f, LiftMost = 0.06f;
        private const float ShotLow = 0.34f;
        private static readonly bool s_shotUp = !LR2RunFlags.HasFlag("-lr2NoShotUp"), s_climbSoft = !LR2RunFlags.HasFlag("-lr2NoClimbSoft");
        private const float DeadBlend = 0.3f, VictimBlend = 0.34f;
        // -lr2NoVictimFade: a man taken from behind stood in play's firing pose from one frame to the next
        private static readonly bool s_victimFade = !LR2RunFlags.HasFlag("-lr2NoVictimFade");

        private readonly SoldierController _soldier;
        private readonly GenericBoneMirror _mirror;
        private readonly Combatant _combatant;
        private readonly System.Random _rng;

        private Transform _hips, _neck, _head;
        private readonly Transform[] _chain = new Transform[3];
        private int _chainCount;
        private Transform _lUp, _lLow, _lHand, _rUp, _rLow, _rHand;
        private readonly Transform[] _thigh = new Transform[2], _shin = new Transform[2], _foot = new Transform[2];
        private bool _ok;

        // p, r: the mirror's own pose; lp, lr: as drawn here, for the frames on which the mirror leaves him alone
        private struct Held { public Transform t; public Vector3 p, lp; public Quaternion r, lr, own; }
        private readonly Held[] _held = new Held[24];
        private int _count;
        private bool _dirty;                    // bones are away from their own pose
        private Transform _gunT;
        private Vector3 _gunAt;
        private Quaternion _gunTurn;
        private Transform _drawnGun;
        private Vector3 _drawnGunAt;
        private Quaternion _drawnGunTurn;
        private int _posedFrame = -10;
        private float _posedAt;

        // what the man is doing
        private float _lastFire = -10f, _alertUntil, _low, _relaxed, _port, _reload, _staged;
        private float _phase, _lastPlants, _lift, _liftSpeed, _still, _sprintedFor, _puff;
        private float _yawBefore, _yawLag, _yawLagSpeed;
        private Vector3 _velBefore, _lag, _lagSpeed;
        private bool _fresh = true;
        private int _drawn = -10;
        private float _deadFor = -1f;
        private float _stabFor = -1f;
        private float _healthWas, _headHigh;
        // gunfire anybody can hear, from whoever: the last shots (place, time, how far)
        private static readonly Vector4[] s_shotAt = new Vector4[24];
        private static readonly float[] s_shotReach = new float[24];
        private static int s_shotNext;
        private float _toldShot = -10f;
        private const float HeardFor = 4f, LoudReach = 30f, QuietReach = 10f;
        /// <summary>True when the man is seen through his own eyes: the pose is worked out and taken back at once, and only the
        /// pose recorder draws it (<see cref="Show"/>).</summary>
        private bool _unseen;

        // idle
        private float _breath, _weightNext, _glanceNext, _weight, _weightSpeed, _weightGoal;
        private Vector2 _glance, _glanceSpeed, _glanceGoal;
        private readonly Vector3[] _stanceOff = new Vector3[2];
        private readonly float[] _toe = new float[2];
        private readonly Vector3[] _off = new Vector3[2];
        private readonly Vector3[] _offSpeed = new Vector3[2];
        private readonly float[] _toeNow = new float[2], _toeSpeed = new float[2];

        // B422: how braced he stands (0..1), how far he drives into a sprint, the trunk over a start or a stop, the jerk of a
        // reload click, the two snap glances after a kill
        private bool _tense;
        private float _brace, _drive, _surge, _surgeSpeed, _clickAt, _killAt = -10f, _killSide = 1f;
        private LR2Spring3 _jerk;
        // the flinch (x gun nose down in degrees, y shoulders up, z gun pulled in), the slap of a reload (x gun nose down, y trunk,
        // z head, degrees), the stagger from a hit, the look up from the magazine and the two looks after a kill, never twice alike
        private LR2Spring3 _flinch, _slap;
        private float _flinchAt = -10f, _missSide = 1f, _staggerFor = -1f, _staggerSize;
        private Vector3 _flinchTo;
        private Vector3 _staggerWay;
        private float _peekAt = 0.55f, _peekTurn = 30f, _killDelay = GlanceAt, _killTurn = GlanceTurn;
        private bool _wasReload;
        private const float HeadStray = 0.04f, LeanMost = 6f;         // metres and degrees: the drawn head stays by its hit box
        private const float GlanceAt = 0.35f, GlanceBetween = 0.4f, GlanceTurn = 25f;
        // B421: the weld to the sight has its own weight, and the knife's coming and going carries the hands over
        private float _weld, _weldRoll;
        private Quaternion _weldTurn = Quaternion.identity;
        private const float WeldSeconds = 0.1f, CarrySeconds = 0.08f;
        private float _carry = -1f;
        private bool _wasKnife, _offClimb, _carryAll;      // _offClimb: a climb began or ended in this frame; then the legs go along, or the whole man changed in one frame
        private const float ClimbCarry = 0.15f;
        private int _carryFrame = -10;
        private readonly Quaternion[] _lastTurns = new Quaternion[24], _fromTurns = new Quaternion[24];
        // B421: what his own eyes saw (gun and hands as play had them), for the eye view of a replay; every soldier alike
        private Transform _eyeTrack, _eyeTrackGun, _eyeTrackL, _eyeTrackR;
        internal const string EyeTrack = "LR2_EyeTrack";

        // hits: x = nose down, y = to the right, z = tilt to the left (degrees); the hips in metres
        private LR2Spring3 _hitChest, _hitHead, _hitHips, _hitGun;

        public LR2BodyLife(SoldierController soldier, GenericBoneMirror mirror)
        {
            ReadFlags();
            _soldier = soldier;
            _mirror = mirror;
            _combatant = soldier.Combatant;
            _rng = new System.Random(LR2Noise.Dice(soldier.GetHashCode(), 911));
            if (_combatant != null && (s_on == 1 || s_trace != null)) _combatant.FrameStart += FrameStart;
            if (s_on != 1) return;
            _hips = mirror.VisualHips;
            _neck = mirror.GetVisualBone(HumanBodyBones.Neck);
            _head = mirror.GetVisualBone(HumanBodyBones.Head);
            foreach (var id in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
            {
                var t = mirror.GetVisualBone(id);
                if (t != null && (_chainCount == 0 || t != _chain[_chainCount - 1])) _chain[_chainCount++] = t;
            }
            _lUp = mirror.VisualLeftUpperArm; _lLow = mirror.VisualLeftLowerArm; _lHand = mirror.VisualLeftHand;
            _rUp = mirror.VisualRightUpperArm; _rLow = mirror.VisualRightLowerArm; _rHand = mirror.VisualRightHand;
            _thigh[0] = mirror.GetVisualBone(HumanBodyBones.LeftUpperLeg); _thigh[1] = mirror.GetVisualBone(HumanBodyBones.RightUpperLeg);
            _shin[0] = mirror.GetVisualBone(HumanBodyBones.LeftLowerLeg); _shin[1] = mirror.GetVisualBone(HumanBodyBones.RightLowerLeg);
            _foot[0] = mirror.GetVisualBone(HumanBodyBones.LeftFoot); _foot[1] = mirror.GetVisualBone(HumanBodyBones.RightFoot);
            _ok = _hips != null && _chainCount > 0 && _head != null && _lHand != null && _rHand != null && _lUp != null && _rUp != null &&
                  _thigh[0] != null && _thigh[1] != null && _shin[0] != null && _shin[1] != null && _foot[0] != null && _foot[1] != null;
            if (!_ok) return;
            if (soldier.Body != null) soldier.Body.Struck += Struck;
            soldier.destroyCancellationToken.Register(() => { EndRecover(); DropView(); });
            if (s_grit)
            {
                System.Action<KillEvent> killed = Killed;
                GameEvents.Killed += killed;
                soldier.destroyCancellationToken.Register(() => GameEvents.Killed -= killed);
                if (s_act)
                {
                    System.Action<NearMissEvent> missed = Missed;
                    GameEvents.NearMiss += missed;
                    soldier.destroyCancellationToken.Register(() => GameEvents.NearMiss -= missed);
                }
            }
            if (s_fix && soldier.transform.Find(EyeTrack) == null)
            {
                _eyeTrack = new GameObject(EyeTrack).transform;
                _eyeTrack.SetParent(soldier.transform, false);
                Transform Node(string name) { var t = new GameObject(name).transform; t.SetParent(_eyeTrack, false); return t; }
                _eyeTrackGun = Node("Gun"); _eyeTrackL = Node("L"); _eyeTrackR = Node("R");
                _eyeTrackGun.gameObject.SetActive(false);
            }
            // his own way to stand: a little wider or narrower, one foot further forward, the toes turned
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                _stanceOff[s] = new Vector3(side * Range(-0.015f, 0.05f), 0f, Range(-0.055f, 0.055f));
                _toe[s] = side * Range(-3f, 9f);
            }
            _breath = Range(0f, 6.28f);
        }

        private float Range(float a, float b) => Mathf.Lerp(a, b, (float)_rng.NextDouble());

        private void Killed(KillEvent e)
        {
            if (e.killer == null || e.killer != _combatant || e.victim == _combatant) return;
            _killAt = Time.time;
            _killSide = -_killSide;
            if (s_act) { _killDelay = Range(0.26f, 0.5f); _killTurn = Range(18f, 36f); }
        }

        // a round goes past his ear: once, not once for every round of a burst
        private void Missed(NearMissEvent e)
        {
            if (e.listener == null || e.listener != _combatant || _soldier.IsDead) return;
            float close = Mathf.Clamp01(1.5f - e.distance);
            if (close < 0.3f || Time.time - _flinchAt < 0.5f) return;
            _flinchAt = Time.time;
            _missSide = _soldier.transform.InverseTransformPoint(e.closestPoint).x >= 0f ? 1f : -1f;
            float k = close * Range(0.8f, 1.2f);
            if (_soldier.AimBlend > 0.5f && _soldier.Stress != null && _soldier.Stress.Firing > 0.5f) k *= 0.4f;      // on his sight he stays on it
            _flinchTo = new Vector3(11f, 0.045f, 0.06f) * k;
        }

        private void NoEyeTrack()
        {
            if (_eyeTrackGun != null) _eyeTrackGun.gameObject.SetActive(false);
        }

        /// <summary>B421: a replay seen through this man's eyes draws gun and hands where play had them, not the low ready or the
        /// sprint carry that others saw.</summary>
        internal static void EyeView(GenericBoneMirror mirror, SoldierController sc, Pose gun, Pose left, Pose right)
        {
            if (mirror == null || sc == null) return;
            LR2Item item = sc.ActiveItem;
            if (!(item is LR2Firearm || item is LR2Melee) || !item.gameObject.activeInHierarchy) item = sc.GetComponentInChildren<LR2Firearm>();
            if (item == null) item = sc.GetComponentInChildren<LR2Melee>();
            Transform lUp = mirror.VisualLeftUpperArm, lLow = mirror.VisualLeftLowerArm, lHand = mirror.VisualLeftHand;
            Transform rUp = mirror.VisualRightUpperArm, rLow = mirror.VisualRightLowerArm, rHand = mirror.VisualRightHand;
            if (lHand == null || rHand == null || lUp == null || rUp == null) return;
            RetargetProxy.Solve(rUp, rLow, rHand, right.position, right.rotation, 1f);
            RetargetProxy.Solve(lUp, lLow, lHand, left.position, left.rotation, 1f);
            if (item != null) item.transform.SetPositionAndRotation(gun.position, gun.rotation);
        }

        // ------------------------------------------------------------------ before anybody reads the frame

        private void FrameStart()
        {
            if (_soldier == null) return;
            ViewBack();
            PutBack();
            if (s_trace != null) { Trace(); Raw(); }
        }

        private int _rawFrame = -1;

        // every frame's play points as numbers, with the layer on or off, so that two runs can be laid beside each other
        private void Raw()
        {
            if (!s_raw || _soldier.IsDead || _rawFrame == Time.frameCount) return;
            _rawFrame = Time.frameCount;
            int n = Read(_now);
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var line = new System.Text.StringBuilder("raw ").Append(_soldier.name.Replace(' ', '_')).Append(' ').Append(_rawFrame);
            for (int i = 0; i < n; i++)
                line.Append(' ').Append(_now[i].x.ToString("F6", ci)).Append(',').Append(_now[i].y.ToString("F6", ci)).Append(',').Append(_now[i].z.ToString("F6", ci));
            s_trace.WriteLine(line);
        }

        /// <summary>Gives the visible bones and the gun the pose the mirror had given them.</summary>
        public void PutBack()
        {
            if (_dirty && !_soldier.IsDead)                                    // a dead body belongs to the ragdoll
                for (int i = 0; i < _count; i++)
                    if (_held[i].t != null) _held[i].t.SetLocalPositionAndRotation(_held[i].p, _held[i].r);
            _dirty = false;
            if (_gunT != null) _gunT.SetLocalPositionAndRotation(_gunAt, _gunTurn);
            _gunT = null;
            if (_viewOn) ViewApply();                   // the pose log has had its look; his own view goes on as it was drawn
            // _count stays: a soldier who dies now still knows how he was drawn (PoseDead)
        }

        private void Apply()
        {
            for (int i = 0; i < _count; i++)
                if (_held[i].t != null) _held[i].t.SetLocalPositionAndRotation(_held[i].lp, _held[i].lr);
            _dirty = true;
            if (_drawnGun == null) return;
            _gunT = _drawnGun;
            _gunT.GetLocalPositionAndRotation(out _gunAt, out _gunTurn);
            _gunT.SetLocalPositionAndRotation(_drawnGunAt, _drawnGunTurn);
        }

        /// <summary>A frame on which the mirror does not draw him (a far bot out of view): he keeps the pose of the last one that did,
        /// or his shadow would jump between the two.</summary>
        public void Hold()
        {
            if (s_on != 1 || _dirty || _unseen || _count == 0 || _soldier.IsDead || Time.frameCount - _posedFrame > 6) return;
            Apply();
        }

        /// <summary>The pose log: a soldier seen through his own eyes (the human at this PC, a watched bot) is recorded as others
        /// see a man, like everybody else; without it the replays would tell the human from the bots. True when it did: only then
        /// <see cref="PutBack"/> after. Everybody else stands as drawn and has to stay so until the cameras have had the frame.</summary>
        public bool Show()
        {
            bool apply = _unseen && !_dirty && _count > 0 && !_soldier.IsDead && Time.frameCount - _posedFrame <= 1;
            if (apply) Apply();
            return apply || !s_fix;          // -lr2NoBodyFix: the old way, everybody's pose was taken back
        }

        // -lr2BodyTrace <file>: play reads the gun, the hit boxes and the eye at the start of a frame. What stands there then must be,
        // to the last digit, what the mirror had left before this class touched anything; the largest difference is written per soldier,
        // beside the largest distance by which the drawn muzzle was moved in between (so that a zero means something).
        private readonly Vector3[] _seen = new Vector3[20];
        private int _seenFrame = -10, _checked;
        private float _worst, _moved, _footOff, _headMoved, _strayMost;
        private Vector3 _headWas;
        private static readonly System.Diagnostics.Stopwatch s_clock = new System.Diagnostics.Stopwatch();
        private static long s_posed;

        private int Read(Vector3[] into)
        {
            int n = 0;
            if (_soldier.ActiveItem is LR2Firearm gun) { into[n++] = gun.Muzzle.position; into[n++] = gun.Muzzle.forward; }
            if (_soldier.ViewCamera != null) into[n++] = _soldier.ViewCamera.transform.position;
            if (!s_raw && _mirror.VisualLeftHand != null) into[n++] = _mirror.VisualLeftHand.position;
            if (!s_raw && _mirror.VisualHips != null) into[n++] = _mirror.VisualHips.position;
            var rag = _soldier.GetComponent<SoldierRagdoll>();
            if (rag != null)
                foreach (var b in rag.Bones)
                    if (b != null && b.collider != null && n < into.Length) into[n++] = b.collider.transform.position;
            return n;
        }

        private readonly Vector3[] _now = new Vector3[20];

        private void Trace()
        {
            if (_seenFrame != Time.frameCount - 1 || _soldier.IsDead) return;
            int n = Read(_now);
            for (int i = 0; i < n; i++) _worst = Mathf.Max(_worst, (_now[i] - _seen[i]).magnitude);
            if (++_checked % 30 != 0) return;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            s_trace.WriteLine(_soldier.name + " frames " + _checked + " points " + n + " worst " + _worst.ToString("F6", ci) + " drawn_muzzle_moved " + _moved.ToString("F3", ci) +
                " braced_head_off " + _strayMost.ToString("F4", ci) + " planted_foot_off " + _footOff.ToString("F4", ci) + " drawn_head_moved " + _headMoved.ToString("F3", ci) +
                " us_per_soldier " + (s_clock.Elapsed.TotalMilliseconds * 1000.0 / System.Math.Max(1L, s_posed)).ToString("F1", ci));
        }

        // ------------------------------------------------------------------ what hits him

        private const float PlayerShow = 1.45f;

        private void Struck(DamageInfo info)
        {
            if (!s_hits || info.amount <= 0f || info.type == DamageType.Fall || info.type == DamageType.Environment) return;
            float k = Mathf.Clamp(info.amount / 14f, 1.2f, 2.1f);      // seen across a street: a knock, not a tumble
            _alertUntil = Time.time + 6f;
            // The player's own body is pushed a third as far (his aim), so replays showed him flinch less than a bot. Made up here,
            // where only the eye sees it.
            if (_soldier.IsLocalPlayer) k *= PlayerShow;
            Vector3 dir = info.direction.sqrMagnitude > 1e-4f ? info.direction.normalized : -_soldier.transform.forward;
            Quaternion undo = Quaternion.Inverse(Quaternion.Euler(0f, _soldier.Yaw, 0f));
            Vector3 d = undo * dir, at = undo * (info.point - (_soldier.transform.position + Vector3.up * 1.15f));
            if (at.sqrMagnitude > 1.5f) at = Vector3.zero;
            // the part that is hit goes the way of the bullet; off the middle it turns him
            Vector3 turn = new Vector3(d.z * 6.5f, Mathf.Clamp(at.x * d.z * -55f, -10f, 10f) + d.x * 3f, -d.x * 5f);
            if (info.zone == HitZone.Head || info.zone == HitZone.Neck)
            {
                _hitHead.Push(Vector3.ClampMagnitude(new Vector3(d.z * 16f, d.x * 12f, -d.x * 8f) * k, 24f), 3.2f, 0.45f);
                turn *= 0.4f;
            }
            else _hitHead.Push(new Vector3(-turn.x * 0.6f + 3f, -turn.y * 0.3f, 0f) * k, 3f, 0.45f);
            if (info.zone == HitZone.Leg) { _hitHips.Push(new Vector3(at.x > 0f ? 0.02f : -0.02f, -0.075f, 0f) * k, 2.2f, 0.55f); turn = new Vector3(8f, 0f, at.x > 0f ? -5f : 5f); }
            else
            {
                _hitHips.Push(new Vector3(d.x * 0.025f, -0.022f, d.z * 0.025f) * k, 2.6f, 0.5f);
                if (info.zone == HitZone.LowerTorso) turn.x = 9f;
            }
            _hitChest.Push(Vector3.ClampMagnitude(turn * k, 17f), 2.2f, 0.42f);
            _hitGun.Push(new Vector3(Range(2f, 6f), turn.y * 0.45f + Range(-2f, 2f), turn.z) * k * (info.zone == HitZone.Arm ? 2.2f : 0.7f), 3.5f, 0.45f);
            // and he has to catch himself with a step the way the round was going
            if (s_act && _staggerFor < 0f && info.zone != HitZone.Leg && info.zone != HitZone.Arm)
            {
                Vector3 way = new Vector3(d.x, 0f, d.z);
                if (way.sqrMagnitude < 0.05f) return;
                _staggerWay = way.normalized;
                _staggerSize = Mathf.Clamp(info.amount / 24f, 0.6f, 1f) * Range(0.85f, 1.15f);
                _staggerFor = 0f;
            }
        }

        // ------------------------------------------------------------------ one frame

        private bool Skips =>
            _soldier.IsProning || _soldier.Movement == null ||
            LR2.World.KillcamDirector.IsPlaying || LR2.World.PoseReplayDriver.Instance != null ||
            _soldier.Movement.State == SoldierMoveState.Rolling || _soldier.Movement.State == SoldierMoveState.Mantling;

        private void Keep(Transform t)
        {
            t.GetLocalPositionAndRotation(out Vector3 p, out Quaternion r);
            _held[_count++] = new Held { t = t, p = p, r = r };
        }

        /// <summary>After the mirror has drawn him.</summary>
        public void Pose()
        {
            if (s_on != 1 || !_ok) return;
            _deadFor = -1f;
            var item = _soldier.ActiveItem;
            var gun = item as LR2Firearm;
            if (gun != null && gun.FiringNow) TellShot(gun);
            _count = 0;
            _drawnGun = null;
            if (s_climb && s_gestures && Climbs()) { NoEyeTrack(); PoseClimb(item, gun); return; }
            _rootY = _soldier.transform.position.y; _rootAt = Time.time;
            if (_climbFor >= 0f) { _landFor = 0f; _climbFor = -1f; _offClimb = s_climbSoft; _carryHips = false; }     // over the edge: now he comes down on it
            if (Skips)
            {
                _fresh = true; EndRecover(); NoEyeTrack(); _regripAt = -1f; _burst = 0;
                // lying, only his own view is looked after: a change of guns there left the picture as empty as standing
                if (LiesInView) OwnView(Mathf.Min(Time.time - _viewAt, 0.05f), item, gun); else DropView();
                LieDown(item);
                return;
            }
            if (_lay) { _lay = false; _layFor = -1f; _offClimb = Time.frameCount - _carryFrame <= 6; _carryHips = _offClimb; }
            // since he was last posed (a throttled bot: every third frame); 0 while the game stands still, and then every spring
            // and clock keeps its value and the pose is the same as before
            float dt = Mathf.Min(Time.time - _posedAt, 0.05f);
            _posedAt = Time.time;
            if (Time.frameCount - _drawn > 6) _fresh = true;
            _drawn = Time.frameCount;

            var movement = _soldier.Movement;
            Vector3 velocity = Vector3.ProjectOnPlane(movement.Velocity, Vector3.up);
            float pace = velocity.magnitude, yaw = _soldier.Yaw, time = Time.time;
            bool throwing = _soldier.IsThrowingGrenade, stabbing = _soldier.IsStabbing;
            bool aiming = _soldier.AimBlend > 0.08f || _soldier.IsAiming;
            bool sprint = _soldier.IsSprinting, crouch = _soldier.IsCrouching;
            bool air = movement.State == SoldierMoveState.InAir || movement.State == SoldierMoveState.Sliding;
            Quaternion frame = Quaternion.Euler(0f, yaw, 0f);

            if (_fresh)
            {
                _low = _relaxed = _reload = 0f;
                _port = sprint ? 1f : 0f;
                _yawBefore = yaw; _yawLag = _yawLagSpeed = 0f;
                _velBefore = velocity; _lag = _lagSpeed = Vector3.zero;
                _lift = _liftSpeed = 0f;
                _hitChest = _hitHead = _hitHips = _hitGun = default;
                _jerk = default; _surge = _surgeSpeed = 0f; _clickAt = 0f;
                _flinch = _slap = default; _staggerFor = -1f; _wasReload = false;
                _drive = sprint ? 1f : 0f;
                _tense = false; _brace = 0f; _carry = -1f;
                if (!_offClimb) _carryFrame = -10;
                _weld = aiming ? 1f : 0f; _weldTurn = Quaternion.identity; _weldRoll = 0f;
                _lastFire = -10f; _alertUntil = 0f; _stabFor = -1f;
                _regripAt = -1f; _burst = 0;
                if (Time.frameCount - _posedFrame > 6) _landFor = -1f;
                _shotsSeen = gun != null ? gun.ShotCounter : 0;
                _shotsOf = gun;
                EndRecover();
                _healthWas = _soldier.Health != null ? _soldier.Health.Current : 0f;
                _headHigh = _head.position.y - _soldier.transform.position.y;
                _still = pace < 0.2f ? 1f : 0f;
                for (int s = 0; s < 2; s++)
                {
                    _off[s] = s_idle && pace < 0.2f && !crouch ? _stanceOff[s] : Vector3.zero;
                    _toeNow[s] = s_idle && pace < 0.2f ? _toe[s] : 0f;
                    _offSpeed[s] = Vector3.zero; _toeSpeed[s] = 0f;
                }
            }

            // ---- B422: what the moment does to him
            var stress = s_grit ? _soldier.Stress : null;
            bool grit = stress != null;
            float tension = grit ? stress.Level : 0f, winded = grit ? stress.Winded : 0f, shooting = grit ? stress.Firing : 0f;
            float duck = grit ? stress.Duck : 0f;
            if (shooting > 0.5f && _soldier.AimBlend > 0.5f) duck *= 0.5f;          // he stays on his sight
            _tense = grit && tension > (_tense ? 0.22f : 0.28f);
            if (_fresh) _brace = _tense ? 1f : 0f;
            else _brace = Mathf.MoveTowards(_brace, _tense ? 1f : 0f, dt / (s_act && duck > 0.2f ? 0.12f : 0.3f));      // a near round: he snaps down
            float braced = _brace * tension;
            // close to the end: hit, pinned or badly hurt, not merely in a fight
            float desperate = s_act ? _brace * Smooth((tension - 0.65f) / 0.3f) : 0f;

            // ---- has he anything to shoot at
            if (gun != null && gun.FiringNow) _lastFire = time;
            // only what a human and a bot share and others can see: anything only a bot knows (its target) would give it away
            float health = _soldier.Health != null ? _soldier.Health.Current : 0f;
            if (health < _healthWas - 0.5f) _alertUntil = Mathf.Max(_alertUntil, time + 6f);
            _healthWas = health;
            if (HearsShots()) _alertUntil = Mathf.Max(_alertUntil, time + 0.1f);
            if (aiming) _alertUntil = Mathf.Max(_alertUntil, time + 1.2f);
            bool calm = !aiming && time - _lastFire > ReadyAfter && time > _alertUntil && !_soldier.IsReloading &&
                        !_soldier.IsSwitchingWeapon && !stabbing && !sprint && !_soldier.WallBlocked && !_tense &&
                        (!air || movement.State == SoldierMoveState.InAir && _low > 0.5f);     // a hop does not put the rifle to the shoulder
            bool wantsLow = s_ready && calm && gun != null && !throwing;
            if (gun != null && gun.FiringNow && !s_fix) _low = 0f;          // he shoots: the gun is there
            else if (s_fix && time - _lastFire < 0.2f && !_fresh)
            {
                // B421: fast, not in one frame. But the round leaves in the first one: the flash stood near the ground (a long rifle: half a metre
                // over it), so that frame has the muzzle nearly up and the kick hides the rest
                if (s_shotUp && gun != null && gun.FiringNow) _low = Mathf.Min(_low, ShotLow);
                _low = Mathf.MoveTowards(_low, 0f, dt / 0.07f);
            }
            else if (_fresh) _low = wantsLow && !_offClimb ? 1f : 0f;          // off a climb he has it at the shoulder, and lowers it from there
            else _low = Mathf.MoveTowards(_low, wantsLow ? 1f : 0f, dt / (wantsLow ? LowerSeconds : RaiseSeconds));
            float low = _low * _low * (3f - 2f * _low);
            _relaxed = Mathf.MoveTowards(_relaxed, aiming || time - _lastFire < 0.5f ? 0f : 1f, dt / 0.25f);

            // at a sprint the rifle is carried across the chest
            // Coming out of a sprint with nothing to shoot at, the rifle goes from across the chest straight down to the low ready; it came
            // level for half a second and sank again.
            _port = Mathf.MoveTowards(_port, sprint && gun != null && !gun.IsSidearm && s_ready ? 1f : 0f, dt / (sprint ? 0.25f : wantsLow ? 0.3f : RaiseSeconds));
            if (wantsLow && _port > 0f && _low < 1f - _port) { _low = 1f - _port; low = _low * _low * (3f - 2f * _low); }

            // ---- the beat of the steps
            var legs = _soldier.Legs;
            float moving = Mathf.Clamp01((pace - 0.3f) / 1.2f) * (air ? 0f : 1f);
            float steps = Mathf.Clamp(1.8f + 0.3f * pace, 1.6f, 3.2f);
            _phase += dt * steps * Mathf.PI * (pace > 0.3f ? 1f : 0f);
            if (legs != null && legs.Plants != _lastPlants)
            {
                // a foot came down: the body is at its lowest
                _lastPlants = legs.Plants;
                if (pace > 0.6f) _phase = Mathf.LerpAngle(_phase * Mathf.Rad2Deg, Mathf.Round(_phase / Mathf.PI) * 180f, 0.5f) * Mathf.Deg2Rad;
            }
            _phase = Mathf.Repeat(_phase, Mathf.PI * 2f);
            float bob = Mathf.Abs(Mathf.Sin(_phase)), side = Mathf.Sin(_phase);

            // ---- breathing and waiting
            _sprintedFor = sprint ? Mathf.Min(8f, _sprintedFor + dt) : Mathf.Max(0f, _sprintedFor - dt * 0.6f);
            _puff = Mathf.MoveTowards(_puff, Mathf.Clamp01(_sprintedFor / 3f), dt * 0.7f);
            _breath = Mathf.Repeat(_breath + dt * Mathf.PI * 2f * Mathf.Lerp(0.27f, 0.65f, _puff), Mathf.PI * 2f);
            float breath = s_idle ? Mathf.Sin(_breath) * Mathf.Lerp(1f, 2.6f, _puff) : 0f;
            float deep = 0f, air01 = 0f, sinceKill = time - _killAt;
            if (grit && s_idle)
            {
                // one breath with the view and the gun; out of breath it is deep, and one after a kill
                float wave = Mathf.Sin(stress.Breath), size = Mathf.Lerp(1f, 3.3f, winded) * (1f + Pulse(sinceKill, 0.6f, 1.5f, 2.8f));
                breath = wave;                                        // the calm size in the old terms,
                deep = wave * (size - 1f);                            // the rest within what the head may move
                air01 = winded * (0.5f + 0.5f * wave);
            }
            _still = Mathf.MoveTowards(_still, pace < 0.2f && !air ? 1f : 0f, dt / (pace < 0.2f ? 0.8f : 0.2f));
            bool waits = s_idle && _still > 0.5f && calm && !throwing;
            // braced: no shifting from foot to foot, and short hard looks
            bool watches = s_idle && _tense && !aiming && !sprint && !throwing && !stabbing && !_soldier.IsReloading && time - _lastFire > 0.6f;
            if (watches && _glanceNext - time > Mathf.Lerp(3f, 0.9f, tension)) _glanceNext = time + Mathf.Lerp(3f, 0.9f, tension) * Range(0.7f, 1.2f);
            if (time > _weightNext) { _weightNext = time + Range(3f, 7f); _weightGoal = _weightGoal > 0f ? Range(-1f, -0.5f) : Range(0.5f, 1f); }
            if (time > _glanceNext)
            {
                _glanceNext = time + (watches ? Mathf.Lerp(3f, 0.9f, tension) * Range(0.7f, 1.2f) : Range(1.6f, 4.5f));
                // mostly ahead, then a look to one side
                _glanceGoal = _rng.NextDouble() < 0.35 ? Vector2.zero : new Vector2((_rng.NextDouble() < 0.5 ? -1f : 1f) * Range(14f, 38f), Range(-4f, 7f));
            }
            Spring(ref _weight, ref _weightSpeed, waits && !_tense ? _weightGoal : 0f, 0.3f, dt);
            Vector2 glanceGoal = waits || s_idle && calm && !sprint ? _glanceGoal * (waits ? 1f : 0.35f) : Vector2.zero;
            if (watches) glanceGoal = _glanceGoal * (_still > 0.5f ? 0.85f : 0.45f);
            float glanceHalf = watches ? 0.09f : calm ? 0.16f : 0.05f;
            // after a kill: a look to each side for the next one
            if (grit && !aiming && time - _lastFire > 0.2f && sinceKill > _killDelay && sinceKill < _killDelay + 2f * GlanceBetween)
            {
                glanceGoal = new Vector2(sinceKill < _killDelay + GlanceBetween ? _killSide * _killTurn : -_killSide * _killTurn, 0f);
                glanceHalf = 0.09f;
            }
            if (s_act && !aiming)
            {
                // in the middle of a reload under fire: one hard look up and out, then back to the gun
                bool reloading = _soldier.IsReloading && gun != null && !gun.IsSidearm;
                if (reloading && !_wasReload) { _peekAt = Range(0.5f, 0.62f); _peekTurn = (_rng.NextDouble() < 0.5 ? -1f : 1f) * Range(28f, 42f); }
                _wasReload = reloading;
                if (reloading && tension > 0.25f && gun.ReloadProgress > _peekAt && gun.ReloadProgress < _peekAt + 0.2f)
                {
                    glanceGoal = new Vector2(_peekTurn, -5f);
                    glanceHalf = 0.05f;
                }
                // the head comes round toward the round that has just passed
                if (time - _flinchAt < 0.4f && shooting < 0.5f && !reloading)
                {
                    glanceGoal = new Vector2(_missSide * 30f, 3f);
                    glanceHalf = 0.05f;
                }
            }
            Spring(ref _glance.x, ref _glanceSpeed.x, glanceGoal.x, glanceHalf, dt);
            Spring(ref _glance.y, ref _glanceSpeed.y, glanceGoal.y, glanceHalf, dt);

            // ---- inertia of what he carries
            Vector3 accel = dt > 1e-5f ? Vector3.ClampMagnitude((velocity - _velBefore) / dt, 18f) : Vector3.zero;
            if (dt > 1e-5f) _velBefore = velocity;
            Vector3 lagGoal = -accel * ((s_act ? 0.0042f : 0.0022f) * (1f + 0.6f * tension));     // the gun is heavy
            Spring(ref _lag.x, ref _lagSpeed.x, lagGoal.x, 0.07f, dt);
            Spring(ref _lag.z, ref _lagSpeed.z, lagGoal.z, 0.07f, dt);
            float turned = Mathf.Clamp(Mathf.DeltaAngle(_yawBefore, yaw), -12f, 12f);
            _yawBefore = yaw;
            _yawLag = Mathf.Clamp(_yawLag - turned * 0.6f, -9f, 9f);
            Spring(ref _yawLag, ref _yawLagSpeed, 0f, 0.09f, dt);

            // he throws his chest into a start and sits back to stop; the reload clicks jerk the gun
            float surge = grit && !air ? Mathf.Clamp(Vector3.Dot(accel, frame * Vector3.forward) * (s_act ? 0.4f : 0.25f) * (1f + 0.5f * tension), s_act ? -6f : -4f, s_act ? 6f : 5f) : 0f;
            Spring(ref _surge, ref _surgeSpeed, surge, 0.1f, dt);
            _drive = Mathf.MoveTowards(_drive, sprint ? 1f : 0f, dt / 0.25f);
            _jerk.Step(Vector3.zero, 7f, 0.5f, dt);
            float clickAt = _soldier.IsReloading && gun != null ? gun.ReloadProgress : 0f;
            if (grit && clickAt > _clickAt)
            {
                bool Crossed(float at) => _clickAt < at && clickAt >= at;
                float hard = s_act ? 0.028f * (0.7f + 0.5f * tension) : 0.015f * (0.7f + 0.3f * tension);
                float slap = s_act && clickAt > _clickAt ? (0.7f + 0.5f * tension) * Range(0.8f, 1.2f) : 0f;       // gun, trunk and head go into each part
                if (Crossed(gun.ReloadMagOutAt)) { _jerk.Push(new Vector3(0f, -hard, 0f), 7f, 0.5f); _slap.Push(new Vector3(6f, 1f, 2f) * slap, 5f, 0.5f); }
                if (Crossed(gun.ReloadMagInAt)) { _jerk.Push(new Vector3(0f, hard, -hard * 0.3f), 7f, 0.5f); _slap.Push(new Vector3(-10f, 3.5f, 6f) * slap, 5f, 0.5f); }
                if (Crossed(gun.ReloadBoltAt)) { _jerk.Push(new Vector3(0f, 0f, -hard), 7f, 0.5f); _slap.Push(new Vector3(5f, 2f, 3f) * slap, 5f, 0.5f); }
            }
            _clickAt = clickAt;
            _slap.Step(Vector3.zero, 5f, 0.5f, dt);
            // there in a tenth of a second and back: driven toward it, so that the first frame is not already half the way
            _flinch.Step(time - _flinchAt < 0.09f ? _flinchTo : Vector3.zero, 4.5f, 0.7f, dt);
            // the stagger: out in 140 ms, the weight on it, back in
            float stagger = 0f;
            if (_staggerFor >= 0f)
            {
                _staggerFor += dt;
                if (_staggerFor >= 0.7f) _staggerFor = -1f;
                else stagger = _staggerFor < 0.14f ? Smooth(_staggerFor / 0.14f) : 1f - Smooth((_staggerFor - 0.34f) / 0.34f);
            }

            _hitChest.Step(Vector3.zero, 2.2f, 0.42f, dt);
            _hitHead.Step(Vector3.zero, 3f, 0.45f, dt);
            _hitHips.Step(Vector3.zero, 2.4f, 0.52f, dt);
            _hitGun.Step(Vector3.zero, 3.5f, 0.45f, dt);

            // ---- gestures
            _stabFor = stabbing && s_gestures ? Mathf.Max(0f, _stabFor) + dt : -1f;
            float throwAt = throwing && s_gestures ? _soldier.ThrowElapsed : -1f;

            if (s_trace != null) { Read(_seen); _seenFrame = Time.frameCount; _headWas = _head.position; s_clock.Start(); }

            Vector3 regripMove = Regrip(dt, gun, out Quaternion regripTurn);

            // ================================================== the pose itself
            Vector3 lHandAt, rHandAt; Quaternion lHandTurn, rHandTurn;
            _lHand.GetPositionAndRotation(out lHandAt, out lHandTurn);
            _rHand.GetPositionAndRotation(out rHandAt, out rHandTurn);
            Vector3 rHandWas = rHandAt; Quaternion rHandWasTurn = rHandTurn;
            bool knife0 = s_knifeStance && item is LR2Melee && !_soldier.IsQuickMelee;          // others see it held elsewhere than his own eyes do
            if (_eyeTrackGun != null)
            {
                bool held = gun != null || item != null && knife0;
                _eyeTrackGun.gameObject.SetActive(held);
                if (held)
                {
                    _eyeTrackGun.SetPositionAndRotation(item.transform.position, item.transform.rotation);
                    _eyeTrackL.SetPositionAndRotation(lHandAt, lHandTurn);
                    _eyeTrackR.SetPositionAndRotation(rHandAt, rHandTurn);
                }
            }
            float back2 = Recover(dt, item, gun, frame, ref lHandAt, ref lHandTurn, ref rHandAt, ref rHandTurn);
            if (back2 > 0f) { _low = Mathf.Max(_low, _holdLow * back2); low = _low * _low * (3f - 2f * _low); }     // and as low as he had it
            _foot[0].GetPositionAndRotation(out Vector3 footL, out Quaternion footLTurn);
            _foot[1].GetPositionAndRotation(out Vector3 footR, out Quaternion footRTurn);
            Vector3 sightAt = default, sightWay = default;
            bool sight = aiming && gun != null && gun.TryGetDrawnSightLine(out sightAt, out sightWay, out _);
            Vector3 itemAt = default; Quaternion itemTurn = default;
            if (item != null) item.transform.GetPositionAndRotation(out itemAt, out itemTurn);

            Keep(_hips);
            for (int i = 0; i < _chainCount; i++) Keep(_chain[i]);
            if (_neck != null) Keep(_neck);
            Keep(_head);
            Keep(_lUp); Keep(_lLow); Keep(_lHand); Keep(_rUp); Keep(_rLow); Keep(_rHand);
            for (int s = 0; s < 2; s++) { Keep(_thigh[s]); Keep(_shin[s]); Keep(_foot[s]); }

            // ---- hips and legs
            Vector3 hipsMove = frame * _hitHips.x;
            // the landing after a climb: the hips give, and the foot that trailed over the edge comes through into a step
            float landDip = 0f, landStep = 1f;
            if (_landFor >= 0f)
            {
                _landFor += dt;
                if (_landFor >= LandSeconds) _landFor = -1f;
                else { landDip = Pulse(_landFor, 0f, 0.09f, LandSeconds); landStep = Smooth(_landFor / 0.24f); }
            }
            hipsMove += Vector3.down * (LandDip * landDip);
            float shift = _weight * (crouch ? 0.012f : 0.028f);
            hipsMove += frame * Vector3.right * shift;
            Vector3 chestTop = _chain[_chainCount - 1].position;

            for (int s = 0; s < 2; s++)
            {
                // the feet take their own places only while they are off the ground or he walks away from them
                bool free = legs == null || !legs.Nailed(s);
                if (free)
                {
                    bool stands = s_idle && pace < 0.25f && !air && !crouch;
                    Vector3 want = stands ? _stanceOff[s] : Vector3.zero;
                    Spring(ref _off[s].x, ref _offSpeed[s].x, want.x, 0.09f, dt);
                    Spring(ref _off[s].z, ref _offSpeed[s].z, want.z, 0.09f, dt);
                    Spring(ref _toeNow[s], ref _toeSpeed[s], stands ? _toe[s] : 0f, 0.09f, dt);
                }
            }
            footL += frame * _off[0]; footR += frame * _off[1];
            // the foot on the side the round is going to takes the step
            int staggers = stagger > 0f && pace < 0.6f && !crouch && !air ? (_staggerWay.x > 0f ? 1 : 0) : -1;
            if (staggers >= 0)
            {
                Vector3 step = frame * _staggerWay * (0.24f * _staggerSize * stagger) + Vector3.up * (0.07f * Mathf.Sin(Mathf.PI * stagger));
                if (staggers == 0) footL += step; else footR += step;
            }
            if (stagger > 0f && !air) hipsMove += (frame * _staggerWay * 0.07f + Vector3.down * 0.035f) * (_staggerSize * stagger);
            if (landStep < 1f)
                footR += frame * Vector3.back * (0.34f * (1f - landStep)) + Vector3.up * (0.13f * Mathf.Sin(Mathf.PI * landStep));
            footLTurn = Quaternion.AngleAxis(_toeNow[0], Vector3.up) * footLTurn;
            footRTurn = Quaternion.AngleAxis(_toeNow[1], Vector3.up) * footRTurn;

            float knife = KnifeStance(dt, item, footL, footR, frame, sprint, pace, moving, out float knifeRun);
            KnifeFeet(dt, knife, pace < 0.25f && !air && !crouch, frame, ref footL, ref footR, ref footRTurn);

            float flight = Flight(dt, gun, aiming, out float flyArm);
            if (flight > 0f) { FlightLegs(flight, frame, ref footL, ref footR); _hips.rotation = Quaternion.AngleAxis(-9f * FlyWave(0.3f) * flight, Vector3.up) * _hips.rotation; }

            // B422: the stab is a step into him
            bool rage = LR2KnifeWay.Rage;
            float lunge = grit && _stabFor >= 0f ? rage ? Pulse(_stabFor, 0.13f, 0.28f, 0.66f) : Pulse(_stabFor, 0.08f, 0.27f, 0.62f) : 0f;
            if (lunge > 0f && !air)
            {
                if (pace < 0.4f && !crouch) footR += frame * Vector3.forward * ((rage ? 0.40f : 0.22f) * lunge) + Vector3.up * (0.06f * Mathf.Sin(Mathf.PI * lunge));
                hipsMove += frame * Vector3.forward * ((rage ? 0.13f : 0.08f) * lunge) + Vector3.down * ((rage ? 0.06f : 0.03f) * lunge);
            }

            float roll = -_weight * 1.6f;
            if (roll != 0f) _hips.rotation = Quaternion.AngleAxis(roll, frame * Vector3.forward) * _hips.rotation;
            _hips.position += hipsMove;

            // upright: a man who walks or stands does not keep his knees bent; the hips come up as far as both legs reach
            float lift = 0f;
            if (s_upright && !crouch && !air && legs != null && legs.Weight > 0.9f && !legs.OnFlight)
                lift = Mathf.Max(0f, Mathf.Min(LiftMost, Mathf.Min(Reach(0, footL), Reach(1, footR)))) * (1f - Mathf.Max(shooting, tension));
            if (_fresh) { _lift = lift; _liftSpeed = 0f; }
            else Spring(ref _lift, ref _liftSpeed, lift, lift < _lift ? 0.025f : 0.09f, dt);
            _lift = Mathf.Clamp(_lift, 0f, LiftMost);
            _hips.position += Vector3.up * _lift;

            // the trunk takes the lift and part of the weight shift back, so that head and shoulders stay over their hit boxes
            Vector3 back = -Vector3.up * _lift - frame * Vector3.right * (shift * 0.6f);
            for (int i = 0; i < _chainCount; i++) _chain[i].position += back / _chainCount;

            // ---- the trunk turns: breathing, the counter-swing of the shoulders, the lunge of a stab or a throw, a hit
            // 12-30: first the shoulder goes back with the arm, then the whole trunk behind the blade
            float cocks = rage && _stabFor >= 0f ? Pulse(_stabFor, 0f, 0.18f, 0.27f) : 0f;
            float stab = _stabFor >= 0f ? (rage ? 1.35f * Pulse(_stabFor, 0.17f, 0.285f, 0.62f) : Pulse(_stabFor, 0.08f, 0.27f, 0.62f)) * (1f - 0.8f * back2) : 0f;     // the lunge unwinds as the rifle is back
            float wind = 0f, fling = 0f;
            if (throwAt >= 0f)
            {
                float release = _soldier.ThrowReleaseSeconds, all = _soldier.ThrowSeconds;
                wind = Pulse(throwAt, 0f, release * 0.65f, release + 0.04f);
                fling = Pulse(throwAt, release * 0.65f, release + 0.08f, all);
            }
            float swing = side * moving * Mathf.Lerp(3.5f, 11f, Mathf.Clamp01((pace - 3f) / 3f)) * _relaxed;
            Vector3 chest = new Vector3(
                -0.9f * breath + landDip * 12f + stab * 13f - cocks * 5f - wind * 6f + fling * 14f + low * 2.5f + (grit ? 3f * Smooth(_drive) : sprint ? 3f : 0f),
                swing - stab * (rage ? 24f : 17f) + cocks * 24f - wind * 27f + fling * 22f + _weight * 1.5f,
                -_weight * 0.6f) + _hitChest.x;
            if (knife > 0f)       // the right side back with the blade; running, the shoulders go against the legs
            {
                chest.y += (Mathf.Lerp(crouch ? 12f : 19f, 10f * _knifePump, knifeRun) - swing * knifeRun) * knife;
                chest.x += 2f * knife * (1f - knifeRun);
            }
            if (flight > 0f) chest += new Vector3(4f * FlyWave(2.1f), 15f * FlyWave(0.5f), 5f * FlyWave(1.4f)) * flight;       // hips one way, shoulders the other
            Quaternion all3 = Turn(frame, chest);
            for (int i = 0; i < _chainCount; i++) _chain[i].rotation = Quaternion.Slerp(Quaternion.identity, all3, 1f / _chainCount) * _chain[i].rotation;

            // ---- B422: low and braced. The most of what asks for it, not the sum, and the head stays by its hit box
            Quaternion braceTurn = Quaternion.identity;
            Vector3 braceMove = Vector3.zero;
            float magwell = 0f;
            if (grit)
            {
                float reloads = Smooth(_reload) * (1f - _soldier.AimBlend);
                if (reloads > 0f && gun != null) magwell = reloads * (1f - Smooth((gun.ReloadProgress - 0.4f) / 0.15f));
                float drop = Mathf.Max(Mathf.Max(0.035f * duck, 0.025f * shooting), Mathf.Max(0.025f * braced, 0.03f * (0.5f + 0.5f * tension) * reloads));
                drop += 0.015f * desperate;
                if (crouch) drop *= 0.5f;
                if (air) drop = 0f;
                float lean = Mathf.Max(Mathf.Max(3f * shooting, 3f * braced), 4f * reloads);
                if (knife > 0f && !crouch && !air) { drop = Mathf.Max(drop, 0.075f * knife); lean = Mathf.Max(lean, 6f * knife); }
                lean = Mathf.Clamp(Mathf.Max(lean, 4f * Smooth(_drive)) + 2.5f * desperate + 4f * duck + _surge + _slap.x.y - 0.9f * deep, -LeanMost, LeanMost);
                Vector3 headWas = _head.position, topWas = _chain[_chainCount - 1].position;
                _hips.position += Vector3.down * drop;
                braceTurn = Turn(frame, new Vector3(lean, 0f, 0f));
                for (int i = 0; i < _chainCount; i++) _chain[i].rotation = Quaternion.Slerp(Quaternion.identity, braceTurn, 1f / _chainCount) * _chain[i].rotation;
                // further out than the head may go: the hips go back under it, which is how a braced man stands
                Vector3 strayed = _head.position - headWas;
                if (strayed.magnitude > HeadStray) _hips.position -= strayed * (1f - HeadStray / strayed.magnitude);
                if (s_trace != null) _strayMost = Mathf.Max(_strayMost, (_head.position - headWas).magnitude);
                // a planted foot stays where it is: hips that moved away from it come down until the leg gets there
                float short_ = 0f;
                if (legs != null && legs.Nailed(0) && staggers != 0) short_ = Mathf.Min(short_, Reach(0, footL));
                if (legs != null && legs.Nailed(1) && lunge <= 0f && staggers != 1) short_ = Mathf.Min(short_, Reach(1, footR));
                if (short_ < 0f) _hips.position += Vector3.up * Mathf.Max(short_, -0.03f);
                braceMove = _chain[_chainCount - 1].position - topWas;
            }
            Vector3 carried = _chain[_chainCount - 1].position - chestTop;

            // ---- the gun: low ready, the swing of the gait, inertia, a knock
            Vector3 pivot = _rUp.position;
            float run = sprint ? 1f : Mathf.Clamp01((pace - 3.4f) / 2f);
            float pitch = low * ReadyPitch + _hitGun.x.x + bob * moving * _relaxed * Mathf.Lerp(0.5f, 2.6f, run);
            float gunYaw = -low * ReadyYaw + _yawLag * _relaxed + _hitGun.x.y + side * moving * _relaxed * Mathf.Lerp(0.8f, 5.5f, run);
            float thrown = throwAt >= 0f ? Mathf.Max(wind, fling) : 0f;
            float port = _port * _port * (3f - 2f * _port);
            pitch += thrown * 38f + flyArm * 9f;
            gunYaw -= thrown * 8f;
            // the flinch dips it; a start leaves it behind and a stop throws its muzzle down; the slaps of a reload
            if (s_act) pitch += _flinch.x.x - 1.5f * _surge * _relaxed * (0.4f + 0.6f * tension) + _slap.x.x * (1f - _soldier.AimBlend);
            Quaternion gunSwing = Turn(frame, new Vector3(pitch, gunYaw + chest.y * 0.3f, _hitGun.x.z));
            Vector3 gunShift = carried
                             + _lag * _relaxed
                             + Vector3.up * ((bob - 0.6f) * moving * _relaxed * Mathf.Lerp(0.008f, 0.028f, run) + breath * Mathf.Lerp(0.0022f, 0.006f, winded) * _relaxed - low * 0.03f)
                             + frame * Vector3.right * (side * moving * _relaxed * Mathf.Lerp(0.004f, 0.022f, run));
            if (s_act) gunShift += frame * Vector3.back * ((_flinch.x.z + 0.03f * desperate) * _relaxed);      // and in against the chest
            Vector3 MoveGun(Vector3 p) => pivot + gunShift + gunSwing * (p - pivot);
            lHandAt = MoveGun(lHandAt); rHandAt = MoveGun(rHandAt);
            lHandTurn = gunSwing * lHandTurn; rHandTurn = gunSwing * rHandTurn;

            // ---- at a sprint: the rifle across the chest, muzzle up to the free side, pumping with the steps
            if (port > 0.001f && gun != null)
            {
                Vector3 want = frame * new Vector3(-0.72f, 0.46f + side * moving * (grit ? 0.11f : 0.08f), 0.46f);
                Quaternion turn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(gunSwing * gun.Muzzle.forward, want), port);
                Vector3 grip = _rUp.position + frame * new Vector3(-0.07f + side * moving * 0.025f, -0.38f + (bob - 0.6f) * moving * 0.04f, 0.23f);
                grip = Vector3.Lerp(rHandAt, grip, port);
                lHandAt = grip + turn * (lHandAt - rHandAt);
                rHandAt = grip;
                lHandTurn = turn * lHandTurn; rHandTurn = turn * rHandTurn;
            }

            // ---- a reload: the clip holds the rifle upright before the face. It is held lower, flatter, the magazine turned to him
            _reload = Mathf.MoveTowards(_reload, s_reload && _soldier.IsReloading && gun != null && !gun.IsSidearm ? 1f : 0f, dt / 0.22f);
            if (_reload > 0f && gun != null)
            {
                // a written reload turns the gun as it should be seen: nothing is laid flat again
                _staged = Mathf.MoveTowards(_staged, gun.ReloadStaged ? 1f : 0f, dt / 0.18f);
                float w = Smooth(_reload) * (1f - _soldier.AimBlend) * (1f - Smooth(_staged));
                Vector3 along = gunSwing * gun.Muzzle.forward;
                float rise = Mathf.Asin(Mathf.Clamp(along.y, -1f, 1f)) * Mathf.Rad2Deg;
                float above = rHandAt.y - (_rUp.position.y - ReloadGripUnder);         // the grip over its place under the shoulder
                float up = Mathf.Clamp01(above / 0.12f + 0.3f) * w;                      // as far as the clip has brought the gun up
                Vector3 across = Vector3.Cross(along, Vector3.up).normalized;
                if (s_fix)
                {
                    // B421: the clip takes the muzzle up to straight and past it; an axis made from the barrel turns over there
                    rise = Mathf.Atan2(along.y, Vector3.Dot(along, frame * Vector3.forward)) * Mathf.Rad2Deg;
                    across = Vector3.ProjectOnPlane(frame * Vector3.left, along).normalized;
                }
                Quaternion flat = Quaternion.AngleAxis(-Mathf.Max(0f, rise - ReloadRise) * w, across);
                Vector3 barrel = flat * along;
                Vector3 under = Vector3.ProjectOnPlane(flat * (gunSwing * -gun.Muzzle.up), barrel);
                Vector3 face = Vector3.ProjectOnPlane(_head.position - rHandAt, barrel);
                float toHim = Vector3.SignedAngle(under, face, barrel), cant = Mathf.Clamp(toHim, -ReloadRoll, ReloadRoll);
                if (s_fix) cant *= Mathf.Clamp01((180f - Mathf.Abs(toHim)) / 60f);     // opposite: either way round would do, so neither
                Quaternion turn = Quaternion.AngleAxis(cant * up, barrel) * flat;
                Vector3 grip = rHandAt + Vector3.down * (Mathf.Clamp(above, 0f, 0.2f) * 0.85f * w);
                if (s_trace != null)
                    s_trace.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "reload {0} {1} w {2:F3} rise {3:F1} above {4:F3} up {5:F2} roll {6:F1} under {7:F3} face {8:F3}",
                        Time.frameCount, _soldier.name.Replace(' ', '_'), w, rise, above, up, toHim, under.magnitude, face.magnitude));
                grip += frame * _jerk.x * (Smooth(_reload) * (1f - _soldier.AimBlend));
                lHandAt = grip + turn * (lHandAt - rHandAt);
                rHandAt = grip;
                lHandTurn = turn * lHandTurn; rHandTurn = turn * rHandTurn;
            }

            // ---- the stab: the knife hand goes out, the other one guards
            Vector3 thrust = Vector3.zero;
            if (stab > 0f && !LR2KnifeWay.Enabled)          // with the knife's own way the arm is stretched already
            {
                thrust = frame * new Vector3(-0.08f, 0.04f, 0.27f) * stab;
                rHandAt += thrust;
                float guard = Mathf.Clamp01(stab * 1.4f);
                lHandAt = Vector3.Lerp(lHandAt, _lUp.position + frame * new Vector3(0.06f, -0.10f, 0.28f), guard * 0.8f);
            }

            // ---- the throw: the left hand leaves the gun, goes back by the ear, comes over and down, and returns
            if (throwAt >= 0f)
            {
                float release = _soldier.ThrowReleaseSeconds, all = _soldier.ThrowSeconds;
                Vector3 shoulder = _lUp.position;
                Vector3 cocked = shoulder + frame * new Vector3(-0.12f, 0.17f, -0.20f);
                Vector3 top = shoulder + frame * new Vector3(-0.04f, 0.34f, 0.30f);
                Vector3 done = shoulder + frame * new Vector3(0.24f, -0.22f, 0.36f);
                Vector3 to; float out_;
                if (throwAt < release * 0.65f) { to = cocked; out_ = Smooth(throwAt / (release * 0.65f)); }
                else if (throwAt < release) { to = Arc(cocked, top, Smooth((throwAt - release * 0.65f) / (release * 0.35f)), frame); out_ = 1f; }
                else if (throwAt < release + 0.2f) { to = Arc(top, done, Smooth((throwAt - release) / 0.2f), frame); out_ = 1f; }
                else { to = done; out_ = 1f - Smooth((throwAt - release - 0.2f) / Mathf.Max(0.1f, all - release - 0.2f)); }
                lHandAt = Vector3.Lerp(lHandAt, to, out_);
                lHandTurn = Quaternion.Slerp(lHandTurn, frame * Quaternion.Euler(-70f, 0f, 90f) * Quaternion.Inverse(frame) * lHandTurn, out_ * 0.7f);
            }

            if (flyArm > 0f) FlightArm(flyArm, frame, ref lHandAt, ref lHandTurn);
            if (_guard > 0f) KnifeHands(knife, Smooth(_guard), knifeRun, flight, moving, tension, item, frame, rHandWas, rHandWasTurn, ref lHandAt, ref lHandTurn, ref rHandAt, ref rHandTurn);
            lHandAt += regripMove; lHandTurn = regripTurn * lHandTurn;
            // B422: out of breath the shoulders heave; flinching and at the end of his rope they are up by his ears
            if (grit)
            {
                float shrug = 0.015f * air01 + (s_act ? Mathf.Max(_flinch.x.y, 0.012f * braced + 0.022f * desperate) : 0f);
                if (shrug > 0.0005f)
                {
                    _rUp.position += Vector3.up * shrug;
                    _lUp.position += Vector3.up * shrug;
                }
            }
            RetargetProxy.Solve(_rUp, _rLow, _rHand, rHandAt, rHandTurn, 1f);
            RetargetProxy.Solve(_lUp, _lLow, _lHand, lHandAt, lHandTurn, 1f);
            if (_reload > 0f) { ElbowIn(_rUp, _rLow, _rHand, frame, _reload); ElbowIn(_lUp, _lLow, _lHand, frame, _reload * (1f - Smooth((Vector3.Distance(lHandAt, rHandAt) - 0.24f) / 0.14f))); }
            if (_guard > 0f) KnifeElbows(knife, Smooth(_guard), knifeRun, frame);
            if (_guard > 0f) KnifeFingers(Smooth(_guard), knifeRun);
            RetargetProxy.Solve(_thigh[0], _shin[0], _foot[0], footL, footLTurn, 1f);
            RetargetProxy.Solve(_thigh[1], _shin[1], _foot[1], footR, footRTurn, 1f);

            // the gun itself stays in the right hand: it goes the way the hand went (an arm at its full length stops short)
            if (item != null)
            {
                _gunT = item.transform;
                _gunT.GetLocalPositionAndRotation(out _gunAt, out _gunTurn);
                _rHand.GetPositionAndRotation(out Vector3 now, out Quaternion nowTurn);
                Quaternion went = nowTurn * Quaternion.Inverse(rHandWasTurn);
                Vector3 gunAt = now + went * (itemAt - rHandWas); Quaternion gunTurn = went * itemTurn;
                if (back2 > 0f && item == _rifle)          // he has it again: it lies in the hands as before the stab, not on its way up
                {
                    gunAt = Vector3.Lerp(gunAt, now + nowTurn * _rifleAt, back2);
                    gunTurn = Quaternion.Slerp(gunTurn, nowTurn * _rifleTurn, back2);
                }
                _gunT.SetPositionAndRotation(gunAt, gunTurn);
                if (Works(gun, out Vector3 partAt, out float partShare, out bool partLeft)) WorkHand(item, gun, partAt, partShare, partLeft);
            }

            // ---- the head: eyes level on what is ahead, a glance, the cheek on the stock, the whip of a hit
            Quaternion keep = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(braceTurn * all3), 0.75f);
            // the head goes down from a near round, to the stock when firing, to the magwell, and a little with a crouch under fire
            float tuck = grit ? 9f * duck + 2f * shooting + 5f * magwell + (crouch ? 3f * braced : 0f) + 5f * desperate + _slap.x.z : 0f;
            Quaternion look = Turn(frame, new Vector3(_glance.y - low * 4f - stab * 6f + tuck, _glance.x, 0f) + _hitHead.x) * keep;
            if (_neck != null) _neck.rotation = Quaternion.Slerp(Quaternion.identity, look, 0.45f) * _neck.rotation;
            _head.rotation = Quaternion.Slerp(Quaternion.identity, look, _neck != null ? 0.55f : 1f) * _head.rotation;
            // a runner holds his eyes level: part of the head's rise and fall is taken up in the neck (a few centimetres at most)
            float high = _head.position.y - _soldier.transform.position.y;
            _headHigh = Mathf.Lerp(_headHigh, high, 1f - Mathf.Exp(-dt / 0.25f));
            if (_neck != null && port > 0f) _neck.position += Vector3.up * (Mathf.Clamp((_headHigh - high) * 0.6f, -0.03f, 0.03f) * port);
            if (s_fix && _neck != null)
            {
                // B421: the weld has a weight of its own; going off the sight it lets go of the last place, not of one that moves away
                bool welds = sight && _soldier.IsAiming;
                _weld = Mathf.MoveTowards(_weld, welds ? 1f : 0f, dt / WeldSeconds);
                if (welds)
                {
                    Vector3 eye = _head.position + _head.up * 0.075f + _soldier.AimDirection * 0.08f;
                    Vector3 off = Vector3.ProjectOnPlane(eye - (sightAt + braceMove), sightWay.normalized);
                    Vector3 go = -Vector3.ClampMagnitude(off, 0.075f) * (1f - _relaxed);
                    Vector3 arm = eye - _neck.position;
                    _weldTurn = Quaternion.Inverse(frame) * Quaternion.FromToRotation(arm, arm + go) * frame;
                    _weldRoll = 7f * (1f - _relaxed);
                }
                if (_weld > 0f)
                {
                    float w = Smooth(_weld);
                    _neck.rotation = Quaternion.Slerp(Quaternion.identity, frame * _weldTurn * Quaternion.Inverse(frame), w) * _neck.rotation;
                    _head.rotation = Quaternion.AngleAxis(_weldRoll * w, _soldier.AimDirection) * _head.rotation;
                }
            }
            else if (sight && _neck != null)
            {
                // where the drawn eye is, and where it is behind the sight
                Vector3 eye = _head.position + _head.up * 0.075f + _soldier.AimDirection * 0.08f;
                Vector3 off = Vector3.ProjectOnPlane(eye - sightAt, sightWay.normalized);
                Vector3 go = -Vector3.ClampMagnitude(off, 0.075f) * (1f - _relaxed);
                Vector3 arm = eye - _neck.position;
                _neck.rotation = Quaternion.FromToRotation(arm, arm + go) * _neck.rotation;
                _head.rotation = Quaternion.AngleAxis(7f * (1f - _relaxed), _soldier.AimDirection) * _head.rotation;
            }

            // B421: the knife comes and goes in one frame for play; drawn, the body goes there
            if (s_fix && s_gestures) CarryOver(dt, item);

            for (int i = 0; i < _count; i++)
            {
                _held[i].t.GetLocalPositionAndRotation(out _held[i].lp, out _held[i].lr);
                _held[i].own = _held[i].lr * Quaternion.Inverse(_held[i].r);
            }
            if (_gunT != null) { _drawnGun = _gunT; _gunT.GetLocalPositionAndRotation(out _drawnGunAt, out _drawnGunTurn); }
            _posedFrame = Time.frameCount;
            if (s_trace != null)
            {
                s_clock.Stop();
                s_posed++;
                if (gun != null) _moved = Mathf.Max(_moved, (gun.Muzzle.position - _seen[0]).magnitude);
                _headMoved = Mathf.Max(_headMoved, (_head.position - _headWas).magnitude);
                // a planted foot must stay where it was put
                if (legs != null && legs.Nailed(0)) _footOff = Mathf.Max(_footOff, (_foot[0].position - footL).magnitude);
                if (legs != null && legs.Nailed(1)) _footOff = Mathf.Max(_footOff, (_foot[1].position - footR).magnitude);
            }
            _fresh = false;
            _dirty = true;
            _unseen = _soldier.IsLocalPlayer || _soldier.IsViewedFirstPerson;
            ShowRifle(back2);
            if (_unseen)
            {
                PutBack();          // his own view is as it was
                if (!OwnView(dt, item, gun))
                {
                    KeepInView(item, gun);
                    if (!_viewOn) RegripInView(regripMove, regripTurn);
                }
                Remember(item);
            }
        }

        // ------------------------------------------------------------------ over an edge

        // The clip for climbing is a jump of the whole body. Drawn over it: the left hand plants on the edge, the trunk goes over it,
        // the legs swing past on the gun's side clear of its top, and he comes down into a step. Where the play capsule goes and how
        // long it takes are the game's own.
        private const float ClimbSeconds = 0.42f, LandSeconds = 0.34f, LandDip = 0.11f, HandFrom = 0.7f;
        private float _climbFor = -1f, _landFor = -1f;
        private Vector3 _edgeAt, _edgeAhead;
        private float _edgeHigh, _climbBase, _rootY, _rootAt = -1f;
        private const float ClimbRise = 0.40f, LateMost = 0.7f;       // seconds of the drawn way up (play: 0.26), metres

        private bool Climbs() => _soldier.Movement != null && _soldier.Movement.State == SoldierMoveState.Mantling && !_soldier.IsDead &&
                                 !LR2.World.KillcamDirector.IsPlaying && LR2.World.PoseReplayDriver.Instance == null;

        /// <summary>Where the edge is that he is going over, looked for the way the game looks for it (only looked: nothing moves).</summary>
        private void FindEdge()
        {
            Vector3 feet = _soldier.transform.position;
            _edgeAhead = Quaternion.Euler(0f, _soldier.Yaw, 0f) * Vector3.forward;
            int mask = LR2Layers.EnvironmentMask;
            _edgeHigh = 1f;
            if (Physics.Raycast(feet + _edgeAhead * 0.77f + Vector3.up * 2.3f, Vector3.down, out var top, 2.3f, mask, QueryTriggerInteraction.Ignore))
                _edgeHigh = Mathf.Clamp(top.point.y - feet.y, 0.4f, 1.9f);
            float face = 0.55f;
            for (float h = Mathf.Max(0.2f, _edgeHigh - 0.12f); h > 0.15f; h -= 0.3f)
                if (Physics.Raycast(feet + Vector3.up * h, _edgeAhead, out var hit, 1.2f, mask, QueryTriggerInteraction.Ignore)) { face = hit.distance; break; }
            _edgeAt = feet + _edgeAhead * face + Vector3.up * _edgeHigh;
        }

        private void PoseClimb(LR2Item item, LR2Firearm gun)
        {
            float dt = Mathf.Min(Time.time - _posedAt, 0.05f);
            _posedAt = Time.time;
            _drawn = Time.frameCount;
            if (_climbFor < 0f) { _offClimb = s_climbSoft; EndRecover(); FindEdge(); _climbBase = Time.time - _rootAt < 0.15f ? Mathf.Min(_rootY, _soldier.transform.position.y) : _soldier.transform.position.y; _climbFor = 0f; DropView(); _regripAt = -1f; _landFor = -1f; }
            else _climbFor += dt;
            float u = Mathf.Clamp01(_climbFor / ClimbSeconds);
            float over = Smooth(u / 0.3f) * (1f - Smooth((u - 0.7f) / 0.3f));                    // the body over the edge
            float plant = _edgeHigh >= HandFrom ? Smooth(u / 0.2f) * (1f - Smooth((u - 0.6f) / 0.25f)) : 0f;
            Quaternion frame = Quaternion.Euler(0f, _soldier.Yaw, 0f);
            Vector3 right = frame * Vector3.right;
            if (s_trace != null) { Read(_seen); _seenFrame = Time.frameCount; _headWas = _head.position; s_clock.Start(); }

            _lHand.GetPositionAndRotation(out Vector3 lAt, out Quaternion lTurn);
            _rHand.GetPositionAndRotation(out Vector3 rAt, out Quaternion rTurn);
            Vector3 rWas = rAt; Quaternion rWasTurn = rTurn;
            _foot[0].GetPositionAndRotation(out Vector3 footL, out Quaternion footLTurn);
            _foot[1].GetPositionAndRotation(out Vector3 footR, out Quaternion footRTurn);
            Vector3 itemAt = default; Quaternion itemTurn = default;
            if (item != null) item.transform.GetPositionAndRotation(out itemAt, out itemTurn);
            // with the knife he climbs with his guard up: play's clip held both arms out level in front of him, and he came over the edge like that
            bool knife = s_knifeStance && s_gestures && item is LR2Melee && !_soldier.IsQuickMelee && !LR2Execution.IsAttacker(_soldier);
            if (knife) KnifeHands(1f, 1f, 0f, 0f, 0f, 0f, item, frame, rWas, rWasTurn, ref lAt, ref lTurn, ref rAt, ref rTurn);

            Keep(_hips);
            for (int i = 0; i < _chainCount; i++) Keep(_chain[i]);
            if (_neck != null) Keep(_neck);
            Keep(_head);
            Keep(_lUp); Keep(_lLow); Keep(_lHand); Keep(_rUp); Keep(_rLow); Keep(_rHand);
            for (int s = 0; s < 2; s++) { Keep(_thigh[s]); Keep(_shin[s]); Keep(_foot[s]); }

            // play lifts him the whole height in a quarter of a second, half a body in a few frames: drawn, he takes longer for it, at a nearly even pace: the steep middle
            // of the way is gone. He is never above where play has him, and there again before he comes down on the edge.
            if (s_climbSoft)
            {
                float y = _soldier.transform.position.y, top = Mathf.Max(y, _edgeAt.y);
                float late = Mathf.Clamp(y - Mathf.Lerp(_climbBase, top, Mathf.Lerp(Mathf.Clamp01(_climbFor / ClimbRise), Smooth(_climbFor / ClimbRise), 0.25f)), 0f, LateMost);
                Vector3 under = Vector3.down * late;
                _hips.position += under;
                lAt += under; rAt += under; footL += under; footR += under;
            }
            // the hips go a little to the side of the planted hand, the trunk leans out over it
            _hips.rotation = Quaternion.AngleAxis(24f * over, _edgeAhead) * _hips.rotation;
            _hips.position += right * (-0.1f * over);
            Vector3 chestWas = _chain[_chainCount - 1].position;
            Quaternion lean = Turn(frame, new Vector3(30f * over, -14f * over, 0f));
            for (int i = 0; i < _chainCount; i++) _chain[i].rotation = Quaternion.Slerp(Quaternion.identity, lean, 1f / _chainCount) * _chain[i].rotation;
            _head.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(lean), 0.6f) * _head.rotation;

            // the legs swing past on the gun's side, clear of the top
            footL = Clear(footL, right, u, 0.30f);
            footR = Clear(footR, right, u, 0.46f);

            // the rifle stays in the right hand, lowered and out to that side
            float low = over;
            Vector3 carried = _chain[_chainCount - 1].position - chestWas;
            Quaternion gunSwing = Turn(frame, new Vector3(24f * low, 16f * low, 0f));
            Vector3 grip = rAt + carried * 0.6f + right * (0.1f * low) + Vector3.down * (0.08f * low);
            lAt = grip + gunSwing * (lAt - rAt) * 1f;
            lTurn = gunSwing * lTurn; rTurn = gunSwing * rTurn; rAt = grip;
            Vector3 palm = _edgeAt - right * 0.24f + _edgeAhead * 0.1f + Vector3.up * 0.04f;
            // only a hand that can get there: beyond the arm's length it stays with the clip
            float arm = Vector3.Distance(_lUp.position, _lLow.position) + Vector3.Distance(_lLow.position, _lHand.position);
            float reach = Vector3.Distance(_lUp.position, palm);
            plant *= 1f - Smooth((reach - arm * 0.97f) / (arm * 0.12f));
            lAt = Vector3.Lerp(lAt, palm, plant);
            lTurn = Quaternion.Slerp(lTurn, Turn(frame, new Vector3(20f, 25f, 0f)) * lTurn, plant);

            RetargetProxy.Solve(_rUp, _rLow, _rHand, rAt, rTurn, 1f);
            RetargetProxy.Solve(_lUp, _lLow, _lHand, lAt, lTurn, 1f);
            RetargetProxy.Solve(_thigh[0], _shin[0], _foot[0], footL, footLTurn, 1f);
            RetargetProxy.Solve(_thigh[1], _shin[1], _foot[1], footR, footRTurn, 1f);
            if (knife) KnifeElbows(1f, 1f - plant, 0f, frame);          // the planted arm keeps the elbow of the reach
            if (s_trace != null)
                s_trace.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "climb {0} u {1:F2} plant {2:F2} reach {3:F2} arm {4:F2} gap {5:F2}",
                    Time.frameCount, u, plant, reach, arm, Vector3.Distance(_lHand.position, palm)));

            if (item != null)
            {
                _gunT = item.transform;
                _gunT.GetLocalPositionAndRotation(out _gunAt, out _gunTurn);
                _rHand.GetPositionAndRotation(out Vector3 now, out Quaternion nowTurn);
                Quaternion went = nowTurn * Quaternion.Inverse(rWasTurn);
                _gunT.SetPositionAndRotation(now + went * (itemAt - rWas), went * itemTurn);
            }
            if (s_climbSoft && s_fix) CarryOver(dt, item);
            for (int i = 0; i < _count; i++)
            {
                _held[i].t.GetLocalPositionAndRotation(out _held[i].lp, out _held[i].lr);
                _held[i].own = _held[i].lr * Quaternion.Inverse(_held[i].r);
            }
            if (_gunT != null) { _drawnGun = _gunT; _gunT.GetLocalPositionAndRotation(out _drawnGunAt, out _drawnGunTurn); }
            _posedFrame = Time.frameCount;
            if (s_trace != null) { s_clock.Stop(); s_posed++; if (gun != null) _moved = Mathf.Max(_moved, (gun.Muzzle.position - _seen[0]).magnitude); }
            _fresh = true;                  // the springs start again after the climb
            _dirty = true;
            _unseen = _soldier.IsLocalPlayer || _soldier.IsViewedFirstPerson;
            if (_unseen)
            {
                PutBack();
                ClimbInView(item, gun, palm, plant, over);
            }
        }

        private Vector3 Clear(Vector3 foot, Vector3 right, float u, float wide)
        {
            float w = Smooth((u - 0.12f) / 0.28f) * (1f - Smooth((u - 0.74f) / 0.26f));
            if (w <= 0f) return foot;
            float past = Vector3.Dot(foot - _edgeAt, _edgeAhead);
            float near = 1f - Smooth((Mathf.Abs(past - 0.1f) - 0.45f) / 0.35f);
            foot += right * (wide * w);
            foot.y += 0.17f * w;                        // knees up
            foot.y = Mathf.Lerp(foot.y, Mathf.Max(foot.y, _edgeAt.y + 0.16f), w * near);
            return foot;
        }

        /// <summary>His own view of it: the rifle drops to the right. The left hand goes to the edge only where the eye can see the edge
        /// and the arm can reach it; otherwise it stays on the rifle (a hand held in the view over nothing reads as broken).</summary>
        private void ClimbInView(LR2Item item, LR2Firearm gun, Vector3 palm, float plant, float over)
        {
            var cam = _soldier.ViewCamera;
            if (gun == null || cam == null || over <= 0.001f) return;
            Transform eye = cam.transform;
            float w = over * (1f - _soldier.AimBlend);
            _views = 0;
            ViewKeepBone(_lUp); ViewKeepBone(_lLow); ViewKeepBone(_lHand); ViewKeepBone(_rUp); ViewKeepBone(_rLow); ViewKeepBone(_rHand);
            ViewKeepBone(item.transform);
            Vector3 at = item.transform.position, lAt = _lHand.position, rAt = _rHand.position;
            Quaternion lTurn = _lHand.rotation, rTurn = _rHand.rotation, gunTurn = item.transform.rotation;
            Quaternion turn = Quaternion.AngleAxis(14f * w, eye.forward * -1f) * Quaternion.AngleAxis(16f * w, eye.right) * Quaternion.AngleAxis(8f * w, eye.up);
            Vector3 to = at + eye.right * (0.06f * w) - eye.up * (0.05f * w);
            RetargetProxy.Solve(_rUp, _rLow, _rHand, to + turn * (rAt - at), turn * rTurn, 1f);
            Vector3 seen = cam.WorldToViewportPoint(palm);
            float inside = seen.z > 0.1f ? Smooth(Mathf.Min(Mathf.Min(seen.x, 1f - seen.x), Mathf.Min(seen.y, 1f - seen.y)) / 0.08f) : 0f;
            float arm = Vector3.Distance(_lUp.position, _lLow.position) + Vector3.Distance(_lLow.position, _lHand.position);
            float reach = Vector3.Distance(_lUp.position, palm);
            float hand = plant * inside * (1f - Smooth((reach - arm * 0.97f) / (arm * 0.12f))) * (1f - _soldier.AimBlend);
            if (s_trace != null)
                s_trace.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "view_climb {0} palm_viewport {1:F2} {2:F2} {3:F2} reach {4:F2} arm {5:F2} hand {6:F2}",
                    Time.frameCount, seen.x, seen.y, seen.z, reach, arm, hand));
            RetargetProxy.Solve(_lUp, _lLow, _lHand, Vector3.Lerp(to + turn * (lAt - at), palm, hand),
                                Quaternion.Slerp(turn * lTurn, Quaternion.AngleAxis(35f, eye.right) * lTurn, hand), 1f);
            item.transform.SetPositionAndRotation(to, turn * gunTurn);
            for (int i = 0; i < _views; i++) _view[i].t.GetLocalPositionAndRotation(out _view[i].lp, out _view[i].lr);
            _viewOn = true;
        }

        // ------------------------------------------------------------------ after the quick knife

        // The blade has done its work after a quarter of a second, but the rifle is only in play again a good while later and the
        // arms stayed out, empty. For the watcher the rifle is back in the old hold at once; play's timing is untouched.
        private const float BladeDone = 0.22f, BackSeconds = 0.16f, RaisedAfter = 0.42f, LetGoSeconds = 0.15f;
        private LR2Firearm _rifle;                       // the rifle whose hold is remembered
        private LR2Firearm _heldGun;                     // the gun whose quiet time is counted
        private Vector3 _holdL, _holdR, _rifleAt;        // hands from the right shoulder in his frame, the gun from the right hand
        private Quaternion _holdLTurn, _holdRTurn, _rifleTurn;
        private Vector3 _muzzleInHand;
        private float _held2, _back = -1f, _had, _holdLow;         // seconds with the rifle held quietly; weight of the old hold; seconds since play has it
        private GameObject _stand;                       // a picture of the rifle while play still has the knife
        private Renderer[] _blade;
        private readonly System.Collections.Generic.List<Mesh> _baked = new System.Collections.Generic.List<Mesh>();

        private float Recover(float dt, LR2Item item, LR2Firearm gun, Quaternion frame, ref Vector3 lAt, ref Quaternion lTurn,
                              ref Vector3 rAt, ref Quaternion rTurn)
        {
            if (!(s_recover || s_raise) || !s_gestures) return 0f;          // the remembered hold serves both
            if (LR2Execution.IsAttacker(_soldier)) return 0f;
            bool quick = _soldier.IsQuickMelee;
            Vector3 shoulder = _rUp.position;
            Quaternion undo = Quaternion.Inverse(frame);
            if (_back < 0f)
            {
                bool quiet = gun != null && !quick && !_soldier.IsSwitchingWeapon && !_soldier.IsReloading && !_soldier.IsThrowingGrenade &&
                             !_soldier.IsSprinting && !_soldier.WallBlocked && _soldier.Movement.State != SoldierMoveState.Sliding &&
                             (WorkOf(gun) == null || !_work.Working);          // a hand at the bolt is not how he holds it
                // a gun out of a case comes with no switch before it: the time held with the old one does not count for it, nor does the way up
                if (!ReferenceEquals(gun, _heldGun)) { _heldGun = gun; _held2 = gun != null && gun.Definition != null ? -gun.Definition.equipTime : 0f; }
                _held2 = quiet ? _held2 + dt : Mathf.Min(_held2, 0f);
                if (_held2 > 0.45f)
                {
                    _rifle = gun;
                    _holdLow = _low;
                    _holdL = undo * (lAt - shoulder); _holdR = undo * (rAt - shoulder);
                    _holdLTurn = undo * lTurn; _holdRTurn = undo * rTurn;
                    Quaternion fromHand = Quaternion.Inverse(rTurn);
                    _rifleAt = fromHand * (gun.transform.position - rAt);
                    _rifleTurn = fromHand * gun.transform.rotation;
                    _muzzleInHand = fromHand * gun.Muzzle.forward;
                    var eye = _soldier.ViewCamera;
                    if (s_raise && eye != null && (_soldier.IsLocalPlayer || _soldier.IsViewedFirstPerson) && _soldier.AimBlend < 0.05f)
                    {
                        RememberHold(gun, eye.transform, lAt, lTurn, rAt, rTurn);
                    }
                }
                if (!s_recover || !quick || _rifle == null || !(item is LR2Melee knife) || knife.SinceStab < BladeDone || _soldier.MeleeReturnItem != _rifle) return 0f;
                _back = 0f; _had = 0f;
                _blade = knife.GetComponentsInChildren<Renderer>(true);
            }
            bool has = !quick && item == _rifle;
            if (has) _had += dt;
            if (!quick && !has || has && (_rifle.FiringNow || _soldier.IsAiming || _soldier.IsSprinting)) { EndRecover(); return 0f; }
            _back = Mathf.MoveTowards(_back, has && _had > RaisedAfter ? 0f : 1f, dt / (_had > RaisedAfter ? LetGoSeconds : BackSeconds));
            if (_had > RaisedAfter && _back <= 0f) { EndRecover(); return 0f; }
            float w = _back * _back * (3f - 2f * _back);
            lAt = Vector3.Lerp(lAt, shoulder + frame * _holdL, w);
            rAt = Vector3.Lerp(rAt, shoulder + frame * _holdR, w);
            if (s_fix)
            {
                if (w >= 0.999f) _lWay = _rWay = default;        // wholly at the hold: the next way out of it is the short one again
                lTurn = frame * SameWay(undo * lTurn, _holdLTurn, w, ref _lWay);
                rTurn = frame * SameWay(undo * rTurn, _holdRTurn, w, ref _rWay, _muzzleInHand);
            }
            else
            {
                lTurn = Quaternion.Slerp(lTurn, frame * _holdLTurn, w);
                rTurn = Quaternion.Slerp(rTurn, frame * _holdRTurn, w);
            }
            return w;
        }

        /// <summary>Swaps the knife for a picture of the rifle half way back to the hold.</summary>
        private void ShowRifle(float w)
        {
            if (_back < 0f) return;
            bool stands = w > 0.5f && !_unseen && _soldier.IsQuickMelee && _soldier.ActiveItem is LR2Melee;
            if (stands && _stand == null) _stand = Picture(_rifle);
            if (_stand != null)
            {
                _stand.SetActive(stands);
                if (stands) _stand.transform.SetPositionAndRotation(_rHand.position + _rHand.rotation * _rifleAt, _rHand.rotation * _rifleTurn);
            }
            for (int i = 0; _blade != null && i < _blade.Length; i++)
                if (_blade[i] != null) _blade[i].forceRenderingOff = stands;
        }

        /// <summary>The rifle as the watcher sees it while play still has the knife, for the killcam; null at all other times.</summary>
        internal Transform RifleShown => _stand != null && _stand.activeSelf ? _stand.transform : null;

        /// <summary>The pose log (between <see cref="Show"/> and <see cref="PutBack"/>): while the drawn recovery shows the rifle and
        /// play still has the knife, the log gets the rifle in the hand and no knife, so that a replay shows what was seen.
        /// Same words in the log as before; <c>-lr2NoKnifeRecover</c> turns it off with the recovery.</summary>
        internal bool LogRifle(out Transform rifle, out Transform knife, out Vector3 at, out Quaternion turn)
        {
            rifle = knife = null; at = default; turn = default;
            if (_back < 0f || _back * _back * (3f - 2f * _back) <= 0.5f || _soldier.IsDead || !_soldier.IsQuickMelee ||
                !(_soldier.ActiveItem is LR2Melee blade) || _rifle == null || Time.frameCount - _posedFrame > 6) return false;
            rifle = _rifle.transform; knife = blade.transform;
            Quaternion hand = _rHand.rotation;
            at = _rHand.position + hand * _rifleAt; turn = hand * _rifleTurn;
            if (rifle.parent != null) { at = rifle.parent.InverseTransformPoint(at); turn = Quaternion.Inverse(rifle.parent.rotation) * turn; }
            return true;
        }

        // B421: the hand of the knife and the hand of the rifle are turned almost half a circle apart. The shortest way between them changed
        // sides while the knife hand still moved, and the drawn right hand flipped 163 degrees in one frame. The way once taken is kept;
        // for the gun hand it is the one that brings the muzzle up from below, not past his face.
        private Quaternion _lWay, _rWay;

        private static Quaternion SameWay(Quaternion from, Quaternion to, float w, ref Quaternion way, Vector3 muzzle = default)
        {
            Quaternion d = to * Quaternion.Inverse(from);
            float kept = way.x * d.x + way.y * d.y + way.z * d.z + way.w * d.w;
            bool other = kept < 0f;
            if (kept == 0f) other = muzzle == default ? d.w < 0f : (Halfway(from, d) * muzzle).y > (Halfway(from, new Quaternion(-d.x, -d.y, -d.z, -d.w)) * muzzle).y;
            if (other) d = new Quaternion(-d.x, -d.y, -d.z, -d.w);
            way = d;
            return Part(from, d, w);
        }

        private static Quaternion Halfway(Quaternion from, Quaternion d) => Part(from, d, 0.5f);

        // the share w of the turn d (which may be the long way round) onto from
        private static Quaternion Part(Quaternion from, Quaternion d, float w)
        {
            float half = Mathf.Acos(Mathf.Clamp(d.w, -1f, 1f)), sin = Mathf.Sin(half);
            if (sin < 1e-4f) return from;
            return Quaternion.AngleAxis(2f * half * Mathf.Rad2Deg * w, new Vector3(d.x, d.y, d.z) / sin) * from;
        }

        private void EndRecover()
        {
            _back = -1f;
            _lWay = _rWay = default;
            for (int i = 0; _blade != null && i < _blade.Length; i++)
                if (_blade[i] != null) _blade[i].forceRenderingOff = false;
            _blade = null;
            if (_stand != null) Object.Destroy(_stand);
            _stand = null;
            for (int i = 0; i < _baked.Count; i++) Object.Destroy(_baked[i]);
            _baked.Clear();
        }

        /// <summary>The meshes of a gun that is put away, and nothing else of it: no scripts, no colliders.</summary>
        private GameObject Picture(LR2Firearm gun)
        {
            var root = new GameObject("LR2_RifleAfterKnife");
            Transform from = gun.transform, to = root.transform;
            to.SetPositionAndRotation(from.position, from.rotation);
            to.localScale = from.lossyScale;
            Matrix4x4 local = from.worldToLocalMatrix;
            var block = new MaterialPropertyBlock();
            foreach (var renderer in gun.GetComponentsInChildren<Renderer>(true))
            {
                var skin = renderer as SkinnedMeshRenderer;
                Mesh mesh = skin != null ? skin.sharedMesh
                          : renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                if (mesh == null || !renderer.enabled || renderer.forceRenderingOff) continue;
                bool shown = true;
                for (var t = renderer.transform; t != null && t != from; t = t.parent) shown &= t.gameObject.activeSelf;
                if (!shown) continue;
                var part = new GameObject(renderer.name) { layer = renderer.gameObject.layer };
                Matrix4x4 m = local * renderer.transform.localToWorldMatrix;
                part.transform.SetParent(to, false);
                part.transform.localPosition = m.GetColumn(3);
                part.transform.localRotation = m.rotation;
                part.transform.localScale = m.lossyScale;
                if (skin != null)          // a skinned part is where its bones are, not where its object is
                {
                    mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                    skin.BakeMesh(mesh, true);
                    _baked.Add(mesh);
                }
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var draw = part.AddComponent<MeshRenderer>();
                draw.sharedMaterials = renderer.sharedMaterials;
                draw.shadowCastingMode = renderer.shadowCastingMode;
                draw.renderingLayerMask = renderer.renderingLayerMask;
                if (renderer.HasPropertyBlock()) { renderer.GetPropertyBlock(block); draw.SetPropertyBlock(block); }
            }
            to.SetParent(_rHand, true);
            return root;
        }

        /// <summary>B421: between the rifle's hold and the knife's, trunk, head and arms are carried over in a moment (play's pose
        /// changes in one frame). Hips and legs are left alone: the feet stay where they stand.</summary>
        private void CarryOver(float dt, LR2Item item)
        {
            bool knife = item is LR2Melee;
            if ((knife != _wasKnife || _offClimb) && Time.frameCount - _carryFrame <= 6)
            {
                _carry = 0f;
                _carryAll = _offClimb;
                System.Array.Copy(_lastTurns, _fromTurns, _lastTurns.Length);
            }
            _offClimb = false;
            _wasKnife = knife;
            _carryFrame = Time.frameCount;
            int end = _carryAll && _carry >= 0f ? _count : _count - 6;          // the last six are the legs
            float span = _carryAll ? ClimbCarry : CarrySeconds;
            if (_carry >= 0f && (_carry += dt) >= span) _carry = -1f;
            if (_carry >= 0f)
            {
                float w = Smooth(_carry / span);
                // getting up, his own hips (lower by the bend of his knees) come in with the rest
                Blend(w, end, item, _carryAll && _carryHips ? HipsOff() * -1f : Vector3.zero);
            }
            else _carryHips = false;
            _hipsOff = HipsOff();
            for (int i = 1; i < _count; i++) _lastTurns[i] = _held[i].t.localRotation;
        }

        /// <summary>How far his drawn hips are from play's, in metres of the world.</summary>
        private Vector3 HipsOff()
        {
            Vector3 local = _hips.localPosition - _held[0].p;
            return _hips.parent != null ? _hips.parent.TransformVector(local) : local;
        }

        // Lying he is not drawn by this class: going down and getting up, the whole man changed from his own pose to play's in one frame
        // (with a knife from the guard to both arms out level). Now one goes over into the other. Others' view only. -lr2NoLieCarry: as before.
        private static readonly bool s_lieCarry = !LR2RunFlags.HasFlag("-lr2NoLieCarry");
        private bool _lay, _carryHips;
        private float _layFor = -1f;
        private Vector3 _hipsOff, _fromHipsOff;

        private void LieDown(LR2Item item)
        {
            if (!s_lieCarry || !s_fix || !s_gestures || !_soldier.IsProning || _soldier.IsDead || _soldier.IsLocalPlayer || _soldier.IsViewedFirstPerson ||
                LR2Execution.IsParticipant(_soldier) || LR2.World.KillcamDirector.IsPlaying || LR2.World.PoseReplayDriver.Instance != null) { _lay = false; _layFor = -1f; return; }
            float dt = Mathf.Min(Time.time - _posedAt, 0.05f);
            _posedAt = Time.time;
            if (!_lay && Time.frameCount - _carryFrame <= 6)
            {
                _layFor = 0f;
                _fromHipsOff = _hipsOff;
                System.Array.Copy(_lastTurns, _fromTurns, _lastTurns.Length);
            }
            _lay = true;
            _carryFrame = Time.frameCount;
            _wasKnife = item is LR2Melee;
            _carry = -1f;
            _hipsOff = Vector3.zero;
            Keep(_hips);
            for (int i = 0; i < _chainCount; i++) Keep(_chain[i]);
            if (_neck != null) Keep(_neck);
            Keep(_head);
            Keep(_lUp); Keep(_lLow); Keep(_lHand); Keep(_rUp); Keep(_rLow); Keep(_rHand);
            for (int s = 0; s < 2; s++) { Keep(_thigh[s]); Keep(_shin[s]); Keep(_foot[s]); }
            if (_layFor >= 0f && (_layFor += dt) >= ClimbCarry) _layFor = -1f;
            if (_layFor < 0f)
            {
                for (int i = 1; i < _count; i++) _lastTurns[i] = _held[i].r;
                _count = 0;
                return;
            }
            if (item != null) { _gunT = item.transform; _gunT.GetLocalPositionAndRotation(out _gunAt, out _gunTurn); }
            Blend(Smooth(_layFor / ClimbCarry), _count, item, _fromHipsOff);
            for (int i = 1; i < _count; i++) _lastTurns[i] = _held[i].t.localRotation;
            for (int i = 0; i < _count; i++)
            {
                _held[i].t.GetLocalPositionAndRotation(out _held[i].lp, out _held[i].lr);
                _held[i].own = _held[i].lr * Quaternion.Inverse(_held[i].r);
            }
            if (_gunT != null) { _drawnGun = _gunT; _gunT.GetLocalPositionAndRotation(out _drawnGunAt, out _drawnGunTurn); }
            _posedFrame = _drawn = Time.frameCount;
            _unseen = false;
            _dirty = true;
        }

        /// <summary>All bones but the hips from <see cref="_fromTurns"/> to where they are now, what he holds along in his hand.</summary>
        private void Blend(float w, int end, LR2Item item, Vector3 hipsFrom)
        {
            Quaternion inHand = Quaternion.Inverse(_rHand.rotation);
            Vector3 at = default; Quaternion turn = default;
            if (item != null) { at = inHand * (item.transform.position - _rHand.position); turn = inHand * item.transform.rotation; }
            if (hipsFrom != Vector3.zero) _hips.position += hipsFrom * (1f - w);
            for (int i = 1; i < end; i++) _held[i].t.localRotation = Quaternion.Slerp(_fromTurns[i], _held[i].t.localRotation, w);
            if (item != null) item.transform.SetPositionAndRotation(_rHand.position + _rHand.rotation * at, _rHand.rotation * turn);
        }

        // ------------------------------------------------------------------ the grip settles after a burst

        // B60 2.5: after a burst (never a tap) the support hand lets the handguard go a little and takes it again. Drawn only, and
        // gone while he aims.
        private const int BurstFrom = 4;
        private const float BurstGap = 0.22f, RegripWait = 0.16f, RegripSeconds = 0.62f;
        private int _shotsSeen, _burst;
        private LR2Firearm _shotsOf;                     // whose counter that is
        private float _lastShot, _regripAt = -1f, _regripW;

        private Vector3 Regrip(float dt, LR2Firearm gun, out Quaternion turn)
        {
            turn = Quaternion.identity;
            if (!s_regrip || !s_gestures || gun == null || gun.IsSidearm) { _regripAt = -1f; _burst = 0; return Vector3.zero; }
            int shots = gun.ShotCounter;
            if (gun != _shotsOf) { _shotsOf = gun; _shotsSeen = shots; _burst = 0; _regripAt = -1f; }
            if (shots != _shotsSeen)
            {
                bool more = shots > _shotsSeen && shots - _shotsSeen < 6;
                _burst = more ? (Time.time - _lastShot < BurstGap ? _burst : 0) + shots - _shotsSeen : 0;
                _shotsSeen = shots;
                _lastShot = Time.time;
            }
            else if (_burst >= BurstFrom && Time.time - _lastShot >= RegripWait) { _regripAt = 0f; _burst = 0; }
            if (_regripAt < 0f) return Vector3.zero;
            bool away = gun.FiringNow || Time.time - _lastShot < 0.05f || _soldier.IsAiming || _soldier.AimBlend > 0.02f || _soldier.IsReloading ||
                        _soldier.IsSwitchingWeapon || _soldier.IsSprinting || _soldier.IsStabbing || _soldier.IsThrowingGrenade || _soldier.WallBlocked;
            _regripW = _regripAt <= 0f ? (away ? 0f : 1f) : Mathf.MoveTowards(_regripW, away ? 0f : 1f, dt / 0.08f);
            _regripAt += dt;
            if (_regripAt >= RegripSeconds || away && _regripW <= 0f) { _regripAt = -1f; return Vector3.zero; }
            // off and back, then a short firm squeeze past the old place
            float off = Pulse(_regripAt, 0f, 0.2f, 0.46f), squeeze = Pulse(_regripAt, 0.36f, 0.47f, RegripSeconds);
            float w = _regripW * (1f - Mathf.Clamp01(_soldier.AimBlend * 5f));
            Vector3 along = gun.Muzzle.forward, up = gun.Muzzle.up, side = Vector3.Cross(up, along);
            turn = Quaternion.AngleAxis((13f * off - 4f * squeeze) * w, along);
            return (-along * 0.022f - up * 0.016f - side * 0.011f) * (off * w) + (up * 0.004f) * (squeeze * w);
        }

        private void RegripInView(Vector3 move, Quaternion turn)
        {
            if (_regripAt < 0f) return;
            _views = 0;
            ViewKeepBone(_lUp); ViewKeepBone(_lLow); ViewKeepBone(_lHand);
            RetargetProxy.Solve(_lUp, _lLow, _lHand, _lHand.position + move, turn * _lHand.rotation, 1f);
            for (int i = 0; i < _views; i++) _view[i].t.GetLocalPositionAndRotation(out _view[i].lp, out _view[i].lr);
            _viewOn = true;
        }

        // ------------------------------------------------------------------ his own view

        // On the way into a slide the arms' clip swings the rifle out of the picture, down and to the right, for a fifth of a second.
        // The drawn arms and gun are held at its edge, the further out the more; the next frame everything is as play left it.
        // Places as the eye sees them (across and down for one metre ahead), and the muzzle's turn about the grip in degrees.
        private const float KeepAcross = 0.28f, KeepDown = 0.50f, KeepTurn = 6f, KeepShare = 0.9f;
        private struct Drawn { public Transform t; public Vector3 p, lp; public Quaternion r, lr; }
        private readonly Drawn[] _view = new Drawn[24];
        private int _views;
        private bool _viewOn;

        private void ViewKeepBone(Transform t)
        {
            t.GetLocalPositionAndRotation(out Vector3 p, out Quaternion r);
            _view[_views++] = new Drawn { t = t, p = p, r = r };
        }

        /// <summary>Draws the gun at another place for this frame's picture, both hands going with it.</summary>
        private void MoveInView(LR2Item item, Vector3 to, Quaternion turned)
        {
            _views = 0;
            ViewKeepBone(_lUp); ViewKeepBone(_lLow); ViewKeepBone(_lHand); ViewKeepBone(_rUp); ViewKeepBone(_rLow); ViewKeepBone(_rHand);
            ViewKeepBone(item.transform);
            Vector3 at = item.transform.position;
            Quaternion turn = turned * Quaternion.Inverse(item.transform.rotation);
            Vector3 lAt = _lHand.position, rAt = _rHand.position, gunAt = item.transform.position;
            Quaternion lTurn = _lHand.rotation, rTurn = _rHand.rotation, gunTurn = item.transform.rotation;
            RetargetProxy.Solve(_rUp, _rLow, _rHand, to + turn * (rAt - at), turn * rTurn, 1f);
            RetargetProxy.Solve(_lUp, _lLow, _lHand, to + turn * (lAt - at), turn * lTurn, 1f);
            item.transform.SetPositionAndRotation(to + turn * (gunAt - at), turn * gunTurn);
            FxFollows(item);
            for (int i = 0; i < _views; i++) _view[i].t.GetLocalPositionAndRotation(out _view[i].lp, out _view[i].lr);
            _viewOn = true;
        }

        private void KeepInView(LR2Item item, LR2Firearm gun)
        {
            var cam = _soldier.ViewCamera;
            if (!s_keep || gun == null || cam == null || _soldier.Movement.State != SoldierMoveState.Sliding) return;
            Transform eye = cam.transform;
            Vector3 grip = eye.InverseTransformPoint(item.transform.position), along = eye.InverseTransformPoint(gun.Muzzle.position) - grip;
            float z = Mathf.Max(0.12f, grip.z), hip = 1f - _soldier.AimBlend;
            Vector3 move = new Vector3(-Over(grip.x / z - KeepAcross, 0.1f) * z, Over(-KeepDown - grip.y / z, 0.1f) * z, 0f) * (KeepShare * hip);
            float back = Over(Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg - KeepTurn, 6f) * KeepShare * hip;
            if (move.sqrMagnitude < 1e-7f && back < 0.05f) return;
            Quaternion turn = Quaternion.AngleAxis(-back, eye.up);
            Vector3 at = item.transform.position, to = at + eye.TransformVector(move);
            MoveInView(item, to, turn * item.transform.rotation);
            if (s_trace != null)
            {
                Vector3 now = eye.InverseTransformPoint(item.transform.position);
                s_trace.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "view_keep {0} grip_across_down {1:F2} {2:F2} drawn {3:F2} {4:F2}",
                    Time.frameCount, grip.x / z, grip.y / z, now.x / now.z, now.y / now.z));
            }
        }

        /// <summary>How much of an excess is taken back: nothing at the edge, and it starts without a corner.</summary>
        private static float Over(float over, float knee) => over <= 0f ? 0f : over * over / (over + knee);

        private void ViewApply()
        {
            for (int i = 0; i < _views; i++)
                if (_view[i].t != null) _view[i].t.SetLocalPositionAndRotation(_view[i].lp, _view[i].lr);
        }

        private void ViewBack()
        {
            if (!_viewOn) return;
            _viewOn = false;
            for (int i = 0; i < _views; i++)
                if (_view[i].t != null) _view[i].t.SetLocalPositionAndRotation(_view[i].p, _view[i].r);
        }

        private const float ReloadGripUnder = 0.27f, ReloadRise = 16f, ReloadRoll = 26f;       // metres, degrees, degrees
        private const float ElbowMost = 28f;

        /// <summary>Turns an arm about the line from shoulder to hand so that the elbow comes in to the ribs; the hand stays.</summary>
        private void ElbowIn(Transform upper, Transform lower, Transform hand, Quaternion frame, float w)
        {
            Vector3 from = upper.position, axis = hand.position - from;
            if (axis.sqrMagnitude < 1e-4f) return;
            axis.Normalize();
            Vector3 elbow = Vector3.ProjectOnPlane(lower.position - from, axis);
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down + frame * Vector3.forward * 0.3f, axis);
            if (elbow.sqrMagnitude < 1e-5f || down.sqrMagnitude < 1e-5f) return;
            float turn = Mathf.Clamp(Vector3.SignedAngle(elbow, down, axis), -ElbowMost, ElbowMost) * Smooth(w);
            Quaternion held = hand.rotation;
            upper.rotation = Quaternion.AngleAxis(turn, axis) * upper.rotation;
            hand.rotation = held;
        }

        private void TellShot(LR2Firearm gun)
        {
            if (Time.time - _toldShot < 0.5f) return;
            _toldShot = Time.time;
            Vector3 at = _soldier.transform.position;
            s_shotAt[s_shotNext] = new Vector4(at.x, at.y, at.z, Time.time);
            s_shotReach[s_shotNext] = gun.IsSuppressed ? QuietReach : LoudReach;
            s_shotNext = (s_shotNext + 1) % s_shotAt.Length;
        }

        private bool HearsShots()
        {
            Vector3 at = _soldier.transform.position;
            for (int i = 0; i < s_shotAt.Length; i++)
            {
                Vector4 shot = s_shotAt[i];
                if (s_shotReach[i] <= 0f || Time.time - shot.w > HeardFor || shot.w > Time.time) continue;
                if (((Vector3)shot - at).sqrMagnitude < s_shotReach[i] * s_shotReach[i]) return true;
            }
            return false;
        }

        /// <summary>How far the hips may come up before this leg is nearly straight.</summary>
        private float Reach(int s, Vector3 ankle)
        {
            Vector3 hip = _thigh[s].position, knee = _shin[s].position;
            float length = (Vector3.Distance(hip, knee) + Vector3.Distance(knee, _foot[s].position)) * KneeStraight;
            float flat = new Vector2(ankle.x - hip.x, ankle.z - hip.z).sqrMagnitude;
            return ankle.y + Mathf.Sqrt(Mathf.Max(0f, length * length - flat)) - hip.y;
        }

        /// <summary>A soldier who has just died: what was added to his arms and trunk fades instead of going in one frame.</summary>
        public void PoseDead()
        {
            NoEyeTrack();
            EndRecover();
            ViewBack();
            DropView();
            bool stabbed = LR2Execution.IsVictim(_soldier);
            if (stabbed && !s_victimFade) { _count = 0; return; }
            if (s_on != 1 || !_ok || _count == 0 || _unseen) return;
            if (_deadFor < 0f) _deadFor = 0f;
            _deadFor += Time.deltaTime;
            float w = 1f - _deadFor / (stabbed ? VictimBlend : DeadBlend);
            if (w <= 0f) { _count = 0; return; }
            if (Time.frameCount - _drawn > 8 && _deadFor < 0.05f) { _count = 0; return; }
            // a man taken from behind: his arms go from where they were seen last straight to where the grip has them. Play's own pose, the rifle
            // at the cheek, was passed on the way: for a moment he aimed with nothing in his hands
            float arms = stabbed ? Smooth(w) : 0f;
            if (stabbed) w = Mathf.Max(0f, 1f - _deadFor / 0.16f);
            for (int i = 0; i < _count; i++)
            {
                var t = _held[i].t;
                if (t == null) continue;
                bool arm = t == _lUp || t == _lLow || t == _lHand || t == _rUp || t == _rLow || t == _rHand;
                t.localRotation = stabbed && arm ? Quaternion.Slerp(t.localRotation, _held[i].lr, arms) : Quaternion.Slerp(Quaternion.identity, _held[i].own, w) * t.localRotation;
            }
        }

        /// <summary>Where others saw his gun last, if they saw it elsewhere than play has it: from there it falls when he dies.</summary>
        public bool DrawnGun(Transform gun, out Vector3 at, out Quaternion turn)
        {
            at = _drawnGunAt; turn = _drawnGunTurn;
            return s_dropDrawn && s_on == 1 && !_unseen && gun != null && _drawnGun == gun && Time.frameCount - _posedFrame <= 2;
        }
        private static readonly bool s_dropDrawn = !LR2RunFlags.HasFlag("-lr2NoDropDrawn");

        // ------------------------------------------------------------------ small mathematics

        /// <summary>A turn in the frame of the soldier: x nose down, y to the right, z tilt to the left.</summary>
        private static Quaternion Turn(Quaternion frame, Vector3 degrees)
        {
            float size = degrees.magnitude;
            return size < 1e-4f ? Quaternion.identity : Quaternion.AngleAxis(size, frame * (degrees / size));
        }

        private static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        /// <summary>0 at <paramref name="from"/>, 1 at <paramref name="peak"/>, 0 again at <paramref name="to"/>.</summary>
        private static float Pulse(float t, float from, float peak, float to) =>
            t < peak ? Smooth((t - from) / Mathf.Max(0.01f, peak - from)) : 1f - Smooth((t - peak) / Mathf.Max(0.01f, to - peak));

        /// <summary>A hand goes round, not through: the middle of the way bows up and out.</summary>
        private static Vector3 Arc(Vector3 a, Vector3 b, float t, Quaternion frame) =>
            Vector3.Lerp(a, b, t) + frame * new Vector3(-0.08f, 0.10f, 0f) * Mathf.Sin(Mathf.PI * t);

        private static void Spring(ref float x, ref float v, float goal, float half, float dt)
        {
            float y = 1.3862944f / half, a = x - goal, b = v + a * y, e = Mathf.Exp(-y * dt);
            x = e * (a + b * dt) + goal;
            v = e * (v - b * y * dt);
        }
    }
}
