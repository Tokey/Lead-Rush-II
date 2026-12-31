using System;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B274 and B275: the body behind the gun. (User 12-16: "recoil is whole body, not just the gun. camera too. like its hitting
    /// a human"; "add flinching to both player and enemy. flich should originate from where they got hit"; "the only diff in
    /// killcam vs player view should be the inputs".)
    /// <para>
    /// A round pushes the stock into the right shoulder. The shoulder gives way first and fast, the torso follows slowly, the hips
    /// take up the rest, and the shooter leans into a long burst and rocks forward when it ends. A bullet that hits pushes the body
    /// at the place it hit and along its path: a hit on the left shoulder turns the body to the left, a hit on the head throws the
    /// head back, a hit on a leg makes the hip give way on that side, a hit on an arm throws the gun. A tenth of a second later the
    /// muscles pull everything together again. Landings, the parts that click during a reload, near misses and explosions go into
    /// the same body.
    /// </para>
    /// <para>
    /// Every soldier has one, the player and the bots alike, and the killcam plays back what it did. It runs after Kinemation's
    /// animation and camera and before everything that reads the gun, the eye or the body: it moves the driver's hips, turns the
    /// three joints of the spine, carries the gun and the hands along, and moves the eye. The springs are solved exactly, so the
    /// motion is the same at every frame rate. <see cref="PutBack"/> takes the turn out again before the next animation.
    /// </para>
    /// Scripted runs keep the old recoil and flinch, because the bots' scores were measured with them.
    /// </summary>
    [DefaultExecutionOrder(130)] // LateUpdate: after Kinemation's camera (0) and the bodycam rig (120)
    [DisallowMultipleComponent]
    public sealed class LR2BodyMotion : MonoBehaviour
    {
        // ------------------------------------------------------------------ the parts of a body
        // Swings a second and damping. Own choice, between what a stiff and a loose torso does; tuned by eye.
        private const float TorsoHz = 3.0f, TorsoDamping = 0.45f;
        private const float ShoulderHz = 7.0f, ShoulderDamping = 0.42f;
        private const float HipsHz = 3.0f, HipsDamping = 0.50f;
        private const float WoundHz = 2.4f, WoundDamping = 0.50f;
        private const float NeckHz = 3.6f, NeckDamping = 0.42f;
        private const float ArmHz = 4.0f, ArmDamping = 0.50f;
        private const float ZoomHz = 5.0f, ZoomDamping = 0.50f;

        // how a turn of the torso is spread over spine, chest and upper chest
        private static readonly float[] SlowShare = { 0.25f, 0.35f, 0.40f }, FastShare = { 0.10f, 0.30f, 0.60f };

        // degrees (metres) that the parts do not get past, however much comes in
        private const float TorsoCap = 5.5f, ShoulderCap = 3.5f, WoundCap = 13f, NeckCap = 18f, GunCap = 14f, SeenWoundCap = 5.5f;
        private const float HipsCap = 0.07f;

        private const float LeanSeconds = 0.25f, LeanShare = 0.30f;   // the shooter leans into a burst
        private const float AnswerAfter = 0.09f;                      // the muscles answer a hit
        private const float WeldSeconds = 0.09f;                      // slower turns of the gun leave the view alone

        private static readonly List<LR2BodyMotion> All = new List<LR2BodyMotion>(24);
        private static int s_enabled = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_enabled = -1;
            All.Clear();
        }

        /// <summary>Live play. <c>-lr2BodyMotion</c> turns it on in scripted runs, <c>-lr2NoBodyMotion</c> turns it off everywhere (to compare).</summary>
        public static bool Enabled
        {
            get
            {
                if (s_enabled < 0) s_enabled = LR2RunFlags.HasFlag("-lr2NoBodyMotion") ? 0 : !LR2RunFlags.IsAutomatedRun || LR2RunFlags.ServesPeople || LR2RunFlags.HasFlag("-lr2BodyMotion") ? 1 : 0;
                return s_enabled == 1;
            }
        }

        private struct Joint { public Transform t; public Vector3 p; public Quaternion r; }

        private SoldierController _soldier;
        /// <summary>Share of a hit's push on the player's own body and gun (user 12-18 06:57); bots keep all of it.</summary>
        private const float PlayerPush = 0.33f;
        private LR2.AI.BotController _bot;
        private SoldierMovement _movement;
        private Transform _hips, _neck, _gun;
        private readonly Transform[] _spine = new Transform[3], _hands = new Transform[2];
        private readonly Vector3[] _handAt = new Vector3[2];
        private readonly Quaternion[] _handTurn = new Quaternion[2];
        private bool _ready;

        private System.Random _rng;
        private int _noise;
        private float _noiseAt;

        // axes of every turn: x = forward (nose down), y = to the right, z = tilt to the left; moves: x right, y up, z forward
        private LR2Spring3 _torso, _shoulder, _hipsMove, _wound, _neckTurn, _gunTurn, _gunMove;
        private LR2Spring _zoom;
        private Vector3 _lean, _leanMove, _answer;
        private float _answerIn, _tempo = 1f, _rollSign = 1f, _rattle, _quake, _nextMiss;
        private Vector3 _weldSlow;
        private float _zoomOn;

        private readonly Joint[] _rest = new Joint[8];
        private int _held;

        /// <summary>The look of the soldier (pitch and yaw) in the frame that is on the screen now.</summary>
        public Quaternion DrawnLook { get; private set; } = Quaternion.identity;
        private int _drawnFrame = -10;
        /// <summary>True when the frame before this one was drawn with <see cref="DrawnLook"/>.</summary>
        public bool LookIsDrawn => Time.frameCount - _drawnFrame <= 1;
        /// <summary>A hit that moves this body, for the drawn-only answer to it (<see cref="LR2BodyLife"/>).</summary>
        public event Action<DamageInfo> Struck;
        /// <summary>World-space move of the hips in this frame; the feet stay where they are (GenericBoneMirror).</summary>
        public Vector3 HipsShift { get; private set; }
        /// <summary>World-space turn of the visible head on top of what the torso does: the eyes stay on the target, the neck gives way on its own.</summary>
        public Quaternion HeadTurn { get; private set; } = Quaternion.identity;

        /// <summary>Checks: what the body does in this frame (degrees; metres for the hips).</summary>
        public Vector3 Torso { get; private set; }
        public Vector3 ViewTurn { get; private set; }
        public Vector3 WeldTurn { get; private set; }
        /// <summary>B290: how hard a blast or a hit still shakes this body (0 = not at all, about 1 = a blast close by).</summary>
        public float Quake => _quake;

        /// <summary>The soldier lives, is set up, and is near enough to be worth the work.</summary>
        public bool Live => _ready && !_soldier.IsDead && (_bot == null || !_bot.IsDistantOffscreenThrottled);

        public void Configure(SoldierController soldier, Transform weaponBone)
        {
            _soldier = soldier;
            _gun = weaponBone;
            _bot = GetComponent<LR2.AI.BotController>();
            var animator = soldier.Animator;
            _hips = LR2Bones.Get(animator, HumanBodyBones.Hips);
            _spine[0] = LR2Bones.Get(animator, HumanBodyBones.Spine);
            _spine[1] = LR2Bones.Get(animator, HumanBodyBones.Chest);
            _spine[2] = LR2Bones.Get(animator, HumanBodyBones.UpperChest);
            _neck = LR2Bones.Get(animator, HumanBodyBones.Neck);
            _hands[0] = LR2Bones.Get(animator, HumanBodyBones.LeftHand);
            _hands[1] = LR2Bones.Get(animator, HumanBodyBones.RightHand);
            // only a rig whose gun and eye hang from the spine can be moved this way (Kinemation's driver)
            _ready = _hips != null && _spine[0] != null && _spine[1] != null && _spine[2] != null && _gun != null && _gun.IsChildOf(_spine[2]) &&
                     _spine[0].IsChildOf(_hips) && soldier.ViewCamera != null;
            _rng = new System.Random(LR2.Weapons.LR2Noise.Dice(GetHashCode(), 397));
            _noise = _rng.Next();
            _noiseAt = (float)_rng.NextDouble() * 500f;
            if (!_ready) return;
            if (!TryGetComponent(out LR2BodyRest rest)) rest = gameObject.AddComponent<LR2BodyRest>();
            rest.Body = this;
            _movement = soldier.Movement;
            if (_movement != null) _movement.Landed += OnLanded;
            GameEvents.NearMiss += OnNearMiss;
            All.Add(this);
        }

        private void OnDestroy()
        {
            if (_movement != null) _movement.Landed -= OnLanded;
            GameEvents.NearMiss -= OnNearMiss;
            All.Remove(this);
        }

        private void OnDisable()
        {
            PutBack();
            TakeZoomOff();
            Calm();
        }

        private float Range(float a, float b) => Mathf.Lerp(a, b, (float)_rng.NextDouble());
        private float Sign() => _rng.NextDouble() < 0.5 ? -1f : 1f;

        /// <summary>A soldier on the ground or on one knee is held up by more than two feet.</summary>
        private float Upright => _soldier.IsProning ? 0.35f : _soldier.IsCrouching ? 0.8f : 1f;

        // ------------------------------------------------------------------ what pushes the body

        /// <summary>One round goes off in the hands.</summary>
        /// <param name="sideways">-1..1: the side the spray goes to with this round.</param>
        public void Shot(in RecoilKick kick, in ShotFeel feel, float sideways, bool aiming)
        {
            if (!Live) return;
            float m = kick.Momentum, s = feel.strength, root = Mathf.Sqrt(m), up = Upright * (aiming ? 0.9f : 1f);
            _tempo = Range(0.93f, 1.07f) / (Mathf.Clamp(feel.settle, 0.7f, 1.4f) * Mathf.Pow(m, 0.12f));
            if (_rng.NextDouble() < 0.7) _rollSign = -_rollSign;
            // the line of the barrel runs above the shoulder joint and right of the spine: the push leans the body back and turns it right
            float a = feel.lean * 0.5f * Mathf.Deg2Rad;
            Vector2 push = new Vector2(0.80f * Range(0.75f, 1.2f) + 0.35f * sideways, 0.55f * Range(0.8f, 1.2f));
            push = new Vector2(push.x * Mathf.Cos(a) + push.y * Mathf.Sin(a), push.y * Mathf.Cos(a) - push.x * Mathf.Sin(a));
            Vector3 torso = new Vector3(-push.y, push.x, 0.25f * _rollSign * Range(0.3f, 1.3f)) * (m * s * up);
            _torso.Push(torso, TorsoHz * _tempo, TorsoDamping);
            _lean += torso;
            _shoulder.Push(new Vector3(-0.50f * Range(0.75f, 1.2f), 0.45f * Range(0.5f, 1.2f) + 0.25f * sideways, 0.5f * _rollSign * Range(0.4f, 1.2f)) * (root * s),
                ShoulderHz * _tempo, ShoulderDamping);
            Vector3 hips = new Vector3(0.0010f * Range(-1f, 1f), -0.0015f * Range(0.7f, 1.3f), -0.0035f * Range(0.8f, 1.2f)) * (m * s * (aiming ? 0.9f : 1f));
            _hipsMove.Push(hips, HipsHz, HipsDamping);
            _leanMove += hips;
            _zoom.Push(0.30f * m * s, ZoomHz, ZoomDamping);
            _rattle = Mathf.Max(_rattle, (0.05f + 0.25f * Mathf.Max(0f, m - 1f)) * s);
        }

        /// <summary>
        /// Something hits the soldier. The push goes to the spot it hit, along its path. Returns the way the view turns
        /// (x to the right, y down), at most 1 long, for the aim.
        /// </summary>
        public Vector2 Hit(in DamageInfo info)
        {
            // the drawn answer also for a far bot out of view: the pose log records him like anybody
            if (_ready && info.amount > 0f && !_soldier.IsDead) Struck?.Invoke(info);
            if (!Live || info.amount <= 0f) return Vector2.zero;
            float k = Mathf.Clamp(info.amount / 28f, 0.35f, 1.7f);
            // user 12-18 06:57 ("the flinching messes with the aim ... make it screenshake mostly"): the push turns the player's own
            // body and gun a third as far; it springs back as before, and the camera shake carries the hit
            if (_soldier.IsLocalPlayer) k *= PlayerPush;
            if (info.type == DamageType.Fall || info.type == DamageType.Environment || info.type == DamageType.Suicide)
            {
                // nothing that came from somewhere: the body winces
                k = Mathf.Min(k, 0.8f);
                _wound.Push(new Vector3(2.2f, Range(-1.5f, 1.5f), Range(-1.5f, 1.5f)) * k, WoundHz, WoundDamping);
                _rattle = Mathf.Max(_rattle, 0.35f * k);
                return Vector2.zero;
            }

            Vector3 dir = info.direction;
            if (dir.sqrMagnitude < 1e-4f) dir = info.attacker != null ? transform.position - info.attacker.transform.position : -transform.forward;
            dir.Normalize();
            bool head = info.zone == HitZone.Head || info.zone == HitZone.Neck;
            Vector3 root = _spine[0].position, nape = _neck != null ? _neck.position : _spine[2].position;
            Vector3 spot = info.point;
            if ((spot - root).sqrMagnitude > 2f) spot = head ? nape + Vector3.up * 0.15f : _spine[2].position;

            Quaternion undo = Quaternion.Inverse(Quaternion.Euler(0f, _soldier.Yaw, 0f));
            Vector3 d = undo * dir, at = undo * (spot - root);
            float up = Upright;
            Vector3 lever = Vector3.Cross(at, d);
            Vector3 turn = Vector3.Scale(lever, new Vector3(12.5f * Range(0.85f, 1.2f), 40f * Range(0.85f, 1.2f), 12.5f * Range(0.85f, 1.2f))) * k;
            turn += new Vector3(0f, Range(-1.2f, 1.2f), Range(-1f, 1f)) * k;                 // no hit is dead centre
            Vector3 whip = turn * -0.30f;                                                  // the head is late
            Vector3 answer = new Vector3(0.8f * k, 0f, 0f);
            float through = 1f;

            if (head)
            {
                Vector3 nod = Vector3.Cross(undo * (spot - nape), d) * 75f + Vector3.Cross(Vector3.up, d) * 5f;
                whip = nod * (k * Range(0.85f, 1.15f));
                through = 0.35f;
            }
            else if (info.zone == HitZone.Arm)
            {
                _gunTurn.Push(Vector3.Cross(undo * (spot - _gun.position), d) * (70f * k) + new Vector3(Range(-2f, 3f), Range(-2f, 2f), Range(-4f, 4f)) * k, ArmHz, ArmDamping);
                _gunMove.Push(d * (0.030f * k), ArmHz, ArmDamping);
                through = 0.5f;
            }
            else if (info.zone == HitZone.Leg)
            {
                float side = at.x >= 0f ? 1f : -1f;
                _hipsMove.Push(new Vector3(0.015f * side, -0.040f, 0f) * (k * up), HipsHz, HipsDamping);
                turn = turn * 0.3f + new Vector3(3f, 0f, -3f * side) * k;
                whip = new Vector3(2f, 0f, 1.5f * side) * k;
            }
            else if (info.zone == HitZone.LowerTorso) turn.x += 3.2f * k;                  // doubles over

            turn *= through * up;
            _wound.Push(turn, WoundHz, WoundDamping);
            _neckTurn.Push(whip, NeckHz, NeckDamping);
            _hipsMove.Push(new Vector3(d.x, 0f, d.z) * (0.018f * k * through), HipsHz, HipsDamping);
            _rattle = Mathf.Max(_rattle, 0.35f * k);
            _answer += answer * up + new Vector3(0.35f * Mathf.Abs(turn.x), -0.25f * turn.y, -0.25f * turn.z);
            if (_answerIn <= 0f) _answerIn = AnswerAfter * Range(0.8f, 1.25f);

            Vector3 seen = head ? whip : turn;
            return Vector2.ClampMagnitude(new Vector2(seen.y, seen.x) / 5f, 1f);
        }

        private void OnLanded(float speed)
        {
            if (!Live || speed < 2f) return;
            float v = Mathf.Min(speed, 14f);
            _hipsMove.Push(new Vector3(0f, -0.0022f * v, 0f), HipsHz, HipsDamping);
            _torso.Push(new Vector3(0.16f * v, Range(-0.04f, 0.04f) * v, Range(-0.05f, 0.05f) * v), TorsoHz, TorsoDamping);
            _neckTurn.Push(new Vector3(0.20f * v, 0f, 0f), NeckHz, NeckDamping);
        }

        /// <summary>Share of a knock that the player's own body, gun and view get: the view then turns at most about 1.5 degrees.</summary>
        private const float PlayerBump = 0.28f;

        /// <summary>
        /// The soldier runs into a wall, a thing or another soldier (LR2Contact). Head on, the hips are stopped and what is above them
        /// carries on; a shoulder that catches something is turned back. The values are peak swings of the springs.
        /// </summary>
        /// <param name="point">where the two touch.</param>
        /// <param name="dir">the level way the upper body carries on, in the world: a walker's own way, for the one who is walked into the walker's.</param>
        /// <param name="vn">metres a second into the obstacle.</param>
        /// <param name="side">-1 the left shoulder, 1 the right, 0 head on.</param>
        /// <param name="shoved">he was walked into: the hips and the gun give way along <paramref name="dir"/> too, and are not stopped.</param>
        public void Bump(Vector3 point, Vector3 dir, float vn, float side, bool shoved = false)
        {
            if (!Live) return;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) return;
            float k = Mathf.Clamp01((vn - 1f) / 5f), share = _soldier.IsLocalPlayer ? PlayerBump : 1f, up = Upright * share;
            Vector3 d = Quaternion.Inverse(Quaternion.Euler(0f, _soldier.Yaw, 0f)) * dir.normalized;
            float way = shoved ? 1f : -1f;
            if (side == 0f)
            {
                Vector3 over = new Vector3(d.z, 0f, -d.x);        // nose down going ahead, tilt to the right going right
                _wound.Push(over * ((2f + 6f * k) * up), WoundHz, WoundDamping);
                _neckTurn.Push(over * ((2f + 4f * k) * up), NeckHz, NeckDamping);
                _hipsMove.Push((d * (way * (0.01f + 0.03f * k)) + Vector3.down * (0.02f * k)) * share, HipsHz, HipsDamping);
                _gunMove.Push(d * (way * (0.01f + 0.03f * k) * share), ArmHz, ArmDamping);
                _gunTurn.Push(new Vector3(-4f * k * share, 0f, 0f), ArmHz, ArmDamping);
            }
            else
            {
                float ahead = d.z >= 0f ? 1f : -1f, turn = (4f + 6f * k) * Mathf.Sign(side);
                // walking ahead, the shoulder that catches goes back: the right one by a turn to the right. One who is walked into
                // has that shoulder pushed the walker's way, so from the front his goes back too
                _wound.Push(new Vector3(ahead, -way * 0.85f * ahead * turn, 0.5f * turn) * up, WoundHz, WoundDamping);
                _neckTurn.Push(new Vector3(2f * k * ahead * up, 0f, 0f), NeckHz, NeckDamping);
                _hipsMove.Push(new Vector3(0f, 0f, way * ahead * 0.01f * k * share), HipsHz, HipsDamping);
                _gunMove.Push(new Vector3(0f, 0f, way * ahead * 0.01f * share), ArmHz, ArmDamping);
            }
        }

        /// <summary>A part clicks during a reload: 0 = the magazine comes out, 1 = it goes in, 2 = the bolt runs forward.</summary>
        public void Click(int part)
        {
            if (!Live) return;
            Vector3 push = part == 0 ? new Vector3(-0.12f, 0.10f, 0.25f) : part == 1 ? new Vector3(0.36f, -0.08f, -0.20f) : new Vector3(0.24f, 0.16f, 0.36f);
            _shoulder.Push(Vector3.Scale(push, new Vector3(Range(0.7f, 1.3f), Range(-0.6f, 1.3f), Range(0.6f, 1.3f))), ShoulderHz * 0.8f, ShoulderDamping);
            _torso.Push(push * Range(0.3f, 0.6f), TorsoHz, TorsoDamping);
        }

        private void OnNearMiss(NearMissEvent e)
        {
            if (!Live || e.listener == null || e.listener != _soldier.Combatant || Time.time < _nextMiss) return;
            float k = Mathf.Clamp01(1.5f - e.distance) * Upright;
            if (k <= 0.02f) return;
            _nextMiss = Time.time + Range(0.12f, 0.2f);
            Vector3 eye = _neck != null ? _neck.position : _spine[2].position;
            float side = Vector3.Dot(e.closestPoint - eye, transform.right) >= 0f ? 1f : -1f;
            // away from the crack of the bullet, and a little smaller
            _wound.Push(new Vector3(0.6f * Range(0.5f, 1.2f), 0.5f * side * Range(-0.4f, 1f), 1.2f * side * Range(0.7f, 1.2f)) * k, WoundHz * 1.2f, WoundDamping);
            _neckTurn.Push(new Vector3(1.2f * Range(0.6f, 1.2f), -0.8f * side * Range(0.2f, 1.2f), 0.8f * side) * k, NeckHz, NeckDamping);
            _hipsMove.Push(new Vector3(-0.003f * side, -0.008f, 0f) * k, HipsHz, HipsDamping);
        }

        /// <summary>The pressure of an explosion reaches everybody within 45 metres.</summary>
        public static void Blast(Vector3 at)
        {
            foreach (var body in All) body.Shake(at);
        }

        private void Shake(Vector3 at)
        {
            if (!Live) return;
            Vector3 away = _spine[2].position - at;
            float distance = away.magnitude;
            if (distance > 45f) return;
            float k = Mathf.Lerp(1.15f, 0.18f, distance / 45f);
            k *= k;
            Vector3 d = Quaternion.Inverse(Quaternion.Euler(0f, _soldier.Yaw, 0f)) * (away / Mathf.Max(0.1f, distance));
            Vector3 turn = Vector3.Cross(Vector3.up, d) * (3.2f * k * Upright) + new Vector3(0f, Range(-1f, 1f), Range(-1.5f, 1.5f)) * k;
            _wound.Push(turn, WoundHz, WoundDamping);
            _neckTurn.Push(turn * 0.8f, NeckHz, NeckDamping);
            _hipsMove.Push(new Vector3(d.x * 0.02f, -0.012f, d.z * 0.02f) * k, HipsHz, HipsDamping);
            _quake = Mathf.Max(_quake, 1.5f * k);
        }

        /// <summary>B440: Visceral knockdown or stumble lurch when a great explosion's shock front hits this soldier.</summary>
        public void BlastShove(Vector3 awayDir, bool knockdown, float strength)
        {
            if (!Live) return;
            awayDir.y = 0f;
            if (awayDir.sqrMagnitude < 1e-4f) awayDir = -transform.forward;
            else awayDir.Normalize();
            float k = Mathf.Clamp(strength, 0.4f, 1.3f) * (knockdown ? 1.45f : 0.72f);
            Vector3 d = Quaternion.Inverse(Quaternion.Euler(0f, _soldier.Yaw, 0f)) * awayDir;
            Vector3 turn = Vector3.Cross(Vector3.up, d) * (5.2f * k * Upright) + new Vector3(0f, Range(-1.8f, 1.8f), Range(-2.4f, 2.4f)) * k;
            _wound.Push(turn, WoundHz, WoundDamping);
            _neckTurn.Push(turn * 0.9f, NeckHz, NeckDamping);
            _hipsMove.Push(new Vector3(d.x * 0.04f, knockdown ? -0.045f : -0.018f, d.z * 0.04f) * k, HipsHz, HipsDamping);
            _quake = Mathf.Max(_quake, knockdown ? 1.8f : 0.9f);
        }

        // ------------------------------------------------------------------ one frame

        private void Advance(float dt)
        {
            if (dt <= 0f) return;
            dt = Mathf.Min(dt, 0.1f);
            if (_answerIn > 0f && (_answerIn -= dt) <= 0f)
            {
                _wound.Push(_answer, WoundHz, WoundDamping);
                _neckTurn.Push(new Vector3(_answer.x * 0.5f, _answer.y * 0.3f, 0f), NeckHz, NeckDamping);
                _answer = Vector3.zero;
            }
            _torso.Step(-LeanShare * _lean, TorsoHz * _tempo, TorsoDamping, dt);
            _shoulder.Step(Vector3.zero, ShoulderHz * _tempo, ShoulderDamping, dt);
            _hipsMove.Step(-LeanShare * _leanMove, HipsHz, HipsDamping, dt);
            _wound.Step(Vector3.zero, WoundHz, WoundDamping, dt);
            _neckTurn.Step(Vector3.zero, NeckHz, NeckDamping, dt);
            _gunTurn.Step(Vector3.zero, ArmHz, ArmDamping, dt);
            _gunMove.Step(Vector3.zero, ArmHz, ArmDamping, dt);
            _zoom.Step(0f, ZoomHz, ZoomDamping, dt);
            float fade = Mathf.Exp(-dt / LeanSeconds);
            _lean *= fade; _leanMove *= fade;
            _rattle *= Mathf.Exp(-dt / 0.20f);
            _quake *= Mathf.Exp(-dt / 0.55f);
            _noiseAt += dt * 20f;
        }

        private bool AtRest =>
            _torso.Calm && _shoulder.Calm && _hipsMove.Calm && _wound.Calm && _neckTurn.Calm && _gunTurn.Calm && _gunMove.Calm &&
            _answerIn <= 0f && _rattle + _quake < 0.003f && _weldSlow.sqrMagnitude < 1e-7f && Mathf.Abs(_zoom.x) < 1e-3f;

        private void LateUpdate()
        {
            HipsShift = Vector3.zero;
            HeadTurn = Quaternion.identity;
            Torso = ViewTurn = WeldTurn = Vector3.zero;
            if (!_ready) return;
            if (_soldier.IsDead) { Forget(); return; }
            DrawnLook = Quaternion.Euler(_soldier.Pitch, _soldier.Yaw, 0f);
            _drawnFrame = Time.frameCount;
            if (!Live) { Calm(); return; }

            float dt = Time.deltaTime;
            Advance(dt);
            var gun = _soldier.ActiveFirearm;
            Quaternion recoil = Quaternion.identity;
            if (gun != null) recoil = gun.RecoilNow;
            bool kicked = recoil.x * recoil.x + recoil.y * recoil.y + recoil.z * recoil.z > 1e-10f;
            if (!kicked && AtRest) return;
            Pose(gun, recoil, dt);
        }

        private void Pose(LR2Firearm gun, Quaternion recoil, float dt)
        {
            var cam = _soldier.ViewCamera;
            if (cam == null || cam.transform.parent == null) return;
            _held = 0;
            Transform eye = cam.transform;
            eye.GetPositionAndRotation(out Vector3 eyeAt, out Quaternion look);
            _gun.GetPositionAndRotation(out Vector3 gunAt, out Quaternion gunTurned);
            Hold(_hips); Hold(_spine[0]); Hold(_spine[1]); Hold(_spine[2]); Hold(_gun);
            for (int i = 0; i < 2; i++)
            {
                if (_hands[i] == null) continue;
                _hands[i].GetPositionAndRotation(out _handAt[i], out _handTurn[i]);
                Hold(_hands[i]);
            }

            Quaternion frame = Quaternion.Euler(0f, _soldier.Yaw, 0f), undo = Quaternion.Inverse(frame);
            float ads = Mathf.Clamp01(_soldier.AimEased), felt = LR2Settings.CameraShake;
            Vector3 torso = Soft(_torso.x, TorsoCap), shoulder = Soft(_shoulder.x, ShoulderCap) + Shiver(), wound = Soft(_wound.x, WoundCap), neck = Soft(_neckTurn.x, NeckCap);

            // hips and spine; the head, the eye, the arms and the gun hang from them
            HipsShift = frame * Soft(_hipsMove.x, HipsCap);
            _hips.position += HipsShift;
            Quaternion turned = Quaternion.identity;
            Vector3 slow = torso + wound;
            for (int i = 0; i < 3; i++)
            {
                Quaternion t = frame * Turn(slow * SlowShare[i] + shoulder * FastShare[i]) * undo;
                _spine[i].rotation = t * _spine[i].rotation;
                turned = t * turned;
            }

            // the view: the neck keeps the eyes on the target, so only a part of it arrives, the fast part more than the slow one
            Vector3 view = new Vector3(
                Mathf.Lerp(0.50f, 0.12f, ads) * torso.x + 0.80f * shoulder.x,
                Mathf.Lerp(0.35f, 0.12f, ads) * torso.y + Mathf.Lerp(0.60f, 0.80f, ads) * shoulder.y,
                0.60f * torso.z + 0.90f * shoulder.z);
            Vector3 head = view + 0.42f * wound + neck;
            float hurt = Mathf.Lerp(0.42f, 0.28f, ads), nod = Mathf.Lerp(0.30f, 0.20f, ads);
            view += Soft(new Vector3(hurt * wound.x + nod * neck.x, hurt * wound.y + nod * neck.y, Mathf.Lerp(0.70f, 0.60f, ads) * wound.z + 0.35f * neck.z), SeenWoundCap);
            HeadTurn = frame * Turn(Soft(head, 24f)) * undo * Quaternion.Inverse(turned);
            Torso = slow + shoulder;
            ViewTurn = view;

            Quaternion seen = frame * Turn(view * felt) * undo;
            Vector3 eyeNow = eyeAt + (eye.position - eyeAt) * felt;
            Quaternion lookNow = seen * look;

            // the gun: at the hip the body carries most of it, in the sight the cheek and the eye do
            _gun.GetPositionAndRotation(out Vector3 bodyAt, out Quaternion bodyTurned);
            float held = Mathf.Lerp(0.35f, 1f, ads);
            Vector3 gunNow = Vector3.Lerp(bodyAt, eyeNow + seen * (gunAt - eyeAt), held);
            Quaternion gunTurn = Quaternion.Slerp(bodyTurned, seen * gunTurned, held);
            if (!_gunTurn.Calm || !_gunMove.Calm)
            {
                float loose = Mathf.Lerp(1f, 0.45f, ads);
                gunTurn = frame * Turn(Soft(_gunTurn.x, GunCap) * loose) * undo * gunTurn;
                gunNow += frame * (Soft(_gunMove.x, 0.05f) * loose);
            }
            _gun.SetPositionAndRotation(gunNow, gunTurn);
            Quaternion carried = gunTurn * Quaternion.Inverse(gunTurned);
            for (int i = 0; i < 2; i++)
                if (_hands[i] != null) _hands[i].SetPositionAndRotation(gunNow + carried * (_handAt[i] - gunAt), carried * _handTurn[i]);

            // the cheek lies on the stock: what the gun does fast, the head does too. (The old killcam's lens did this by accident;
            // it is why the recoil looked better there.)
            Quaternion lookBack = Quaternion.Inverse(look);
            Vector3 jump = ToVector(lookBack * gunTurned * recoil * Quaternion.Inverse(gunTurned) * look);
            if (dt > 0f) _weldSlow += (jump - _weldSlow) * (1f - Mathf.Exp(-dt / WeldSeconds));
            float weld = gun != null && gun.Definition != null ? gun.Definition.recoilKick.Weld : 0.6f;
            Vector3 cheek = (jump - _weldSlow) * weld;
            WeldTurn = cheek;
            eye.SetPositionAndRotation(eyeNow, lookNow * Turn(cheek * felt));

            TakeZoomOff();
            _zoomOn = Mathf.Clamp(_zoom.x, -2f, 2.5f) * felt;
            cam.fieldOfView += _zoomOn;
        }

        private Vector3 Shiver()
        {
            float size = _rattle + _quake;
            if (size < 0.003f) return Vector3.zero;
            return new Vector3(LR2Noise.Value(_noise, _noiseAt), 0.6f * LR2Noise.Value(_noise + 1, _noiseAt * 0.93f), LR2Noise.Value(_noise + 2, _noiseAt * 1.07f)) * size;
        }

        private void Hold(Transform t)
        {
            t.GetLocalPositionAndRotation(out Vector3 p, out Quaternion r);
            _rest[_held++] = new Joint { t = t, p = p, r = r };
        }

        /// <summary>
        /// Gives the joints back the pose the animation gave them. Runs in Update after every soldier has aimed and fired (they all
        /// see and hit what was drawn) and before Kinemation reads the rig.
        /// </summary>
        public void PutBack()
        {
            if (_held == 0) return;
            if (!_soldier.IsDead)                                   // a dead body belongs to the ragdoll
                for (int i = 0; i < _held; i++)
                    if (_rest[i].t != null) _rest[i].t.SetLocalPositionAndRotation(_rest[i].p, _rest[i].r);
            _held = 0;
        }

        /// <summary>Takes the punch out of the field of view before anything reads it as the zoom of the gun.</summary>
        public void TakeZoomOff()
        {
            if (_zoomOn == 0f) return;
            if (_soldier != null && _soldier.ViewCamera != null) _soldier.ViewCamera.fieldOfView -= _zoomOn;
            _zoomOn = 0f;
        }

        private void Forget()
        {
            _held = 0;
            TakeZoomOff();
            Calm();
        }

        private void Calm()
        {
            _torso = _shoulder = _hipsMove = _wound = _neckTurn = _gunTurn = _gunMove = default;
            _zoom = default;
            _lean = _leanMove = _answer = _weldSlow = Vector3.zero;
            _answerIn = _rattle = _quake = 0f;
        }

        // ------------------------------------------------------------------ small mathematics

        /// <summary>The turn about the direction of <paramref name="degrees"/> by its length.</summary>
        private static Quaternion Turn(Vector3 degrees)
        {
            float size = degrees.magnitude;
            return size < 1e-6f ? Quaternion.identity : Quaternion.AngleAxis(size, degrees / size);
        }

        private static Vector3 ToVector(Quaternion q)
        {
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            var axis = new Vector3(q.x, q.y, q.z);
            float size = axis.magnitude;
            return size < 1e-7f ? Vector3.zero : axis * (2f * Mathf.Atan2(size, q.w) * Mathf.Rad2Deg / size);
        }

        /// <summary>Small values pass, large ones run into a soft wall at <paramref name="cap"/>.</summary>
        private static Vector3 Soft(Vector3 v, float cap)
        {
            float size = v.magnitude;
            return size < cap * 0.02f ? v : v * (cap * (float)Math.Tanh(size / cap) / size);
        }
    }
}
