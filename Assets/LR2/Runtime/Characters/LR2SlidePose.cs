using LR2.AI;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// The upper body of a smooth slide (user 12-24: "Need a smoother slide too"). The clip throws the trunk back and the arms with it:
    /// the head went 75 cm backwards and forwards again in 0.8 s, up to 9 cm a frame, and the gun stood on end at the get-up. Here
    /// the eye has a way of its own: down over the hips, along, and up to where the next pose has the head, all on one curve
    /// (<see cref="LR2Glide"/>). The trunk follows the eye, so the soldier sits up in the slide, and the gun keeps its place in front of
    /// the eye. The legs and hips are the clip's. In the sight eye and gun move as one piece: the line of the shot stays.
    /// Like the falls it takes its pose out of the skeleton again before Kinemation reads it (<see cref="PutBack"/>).
    /// </summary>
    [DefaultExecutionOrder(128)]    // LateUpdate: after the falls (127), before the contact (129), the body springs (130) and the visible mesh (550)
    [DisallowMultipleComponent]
    public sealed class LR2SlidePose : MonoBehaviour
    {
        private static readonly float EyeHeight = LR2RunFlags.Number("-lr2SlideEye", 0.92f);     // metres over the feet
        private static readonly float EyeTau = LR2RunFlags.Number("-lr2SlideEyeTau", 0.075f);
        private const float EyeAhead = 0.02f;           // metres in front of the hips
        private const float GunTau = 0.045f;
        private const float RiseSeconds = 0.36f;        // from the slide's place to the place of the next pose
        private const float LeaveSeconds = 0.20f;       // then what is left of the lag
        private const float NeckBack = 0.10f, NeckDown = 0.17f;     // of the eye
        // coming up the hips rise faster than the eye did: it ended inside the vest. The eye leads the trunk up, and is never nearer to the neck than this
        private const float RiseTau = 0.05f, OverHips = 0.55f, NeckLeastBack = 0.085f, NeckLeastDown = 0.13f;

        // B421, off unless asked for (-lr2SlideSpine): the trunk of a slide as one gentle curve (SpineBend degrees from its lowest to its
        // highest piece), the neck leading the hips by no more than NeckLeadMost. Eye, gun and hands stay, but this is the spine the hit
        // boxes are on: the head box moved 23 cm and the arms 30 cm from where they were. Drawn alone, the head would leave its box instead.
        private static readonly bool EvenSpine = LR2RunFlags.HasFlag("-lr2SlideSpine");
        private const float NeckLeadMost = 0.14f, SpineBend = 4f;
        // B421: the kick is taken off the gun before its way is smoothed and put on again after: it had eaten the recoil from the hip
        private static readonly bool KeepKick = !LR2RunFlags.HasFlag("-lr2NoSlideRecoil");
        // B421: the trigger pulled right at the start of a slide, the round left a gun still across the chest (MK18 53 degrees off). It turns
        // onto the line of sight in two frames, as far as a slide holds it anyway. Only the drawn gun, and nothing of it in the sight.
        private static readonly bool TurnsToFire = !LR2RunFlags.HasFlag("-lr2NoSlideFireTurn");
        private const float FromFireSeconds = 0.18f, SlideHoldsOff = 12f;      // degrees off the line of sight
        // over two or three frames and not one and a half: 24 to 35 degrees in the frame of the first round (-lr2NoFireSpread: as that was)
        private static readonly float ToFireSeconds = LR2RunFlags.HasFlag("-lr2NoFireSpread") ? 0.022f : 0.030f;
        private float _toFire;

        // 12-30: getting up a man throws his head and chest forward over the foot. Here the hips shot ahead and the eye came after them: he
        // rose leaning back, and the pouches on his chest swung up in front of his own eye (-lr2NoSlideLead: as that was)
        private static readonly bool LeadsUp = !LR2RunFlags.HasFlag("-lr2NoSlideLead");
        private const float HeadLeads = 0.10f;          // metres the eye is ahead of the hips while he comes up

        private struct Joint { public Transform t; public Vector3 p; public Quaternion r; }

        private SoldierController _soldier;
        private SoldierMovement _movement;
        private LR2Legs _legs;
        private bool _eyeOnHips;
        private BotController _bot;
        private Transform _hips, _neck, _head, _gun, _left, _right;
        private readonly Transform[] _spine = new Transform[3];
        private int _spineCount;
        private bool _ready;
        private readonly Joint[] _held = new Joint[8];
        private int _heldCount;

        private bool _active, _haveLast;
        private float _over = -1f;                      // seconds since he began to come up, below 0 before
        private LR2Glide _side, _up, _ahead;            // the eye, from the feet, in the frame of the view's yaw
        private Vector3 _last, _lastWay;
        private Vector3 _neckFrom;                      // the neck under the eye when the slide began
        private float _in, _top;                       // seconds in the pose; the eye's height when it began: into a slide it only goes down
        private const float NeckInSeconds = 0.20f;
        private Vector3 _gunAt1, _gunAt2;
        private Quaternion _gunTurn1, _gunTurn2;

        /// <summary>How much of the pose is his own (0 in every other state).</summary>
        public float Weight { get; private set; }

        /// <summary>A slide or its get-up is posed here. The legs give the hips a softer way up then (<see cref="LR2Legs.HipsLate"/>).</summary>
        public bool Active => _active;

        public void Configure(SoldierController soldier, Transform weaponBone)
        {
            _soldier = soldier;
            _movement = soldier.Movement;
            _gun = weaponBone;
            _bot = GetComponent<BotController>();
            var a = soldier.Animator;
            _hips = LR2Bones.Get(a, HumanBodyBones.Hips);
            _neck = LR2Bones.Get(a, HumanBodyBones.Neck);
            _head = LR2Bones.Get(a, HumanBodyBones.Head);
            _left = LR2Bones.Get(a, HumanBodyBones.LeftHand);
            _right = LR2Bones.Get(a, HumanBodyBones.RightHand);
            _spineCount = 0;
            foreach (var bone in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
            {
                var t = LR2Bones.Get(a, bone);
                if (t != null && (_spineCount == 0 || t != _spine[_spineCount - 1])) _spine[_spineCount++] = t;
            }
            _ready = _movement != null && _hips != null && _neck != null && _head != null && _left != null && _right != null && _spineCount > 0 && _gun != null &&
                     soldier.ViewCamera != null && _gun.IsChildOf(_spine[0]) && _spine[0].IsChildOf(_hips);
            if (!_ready) { enabled = false; return; }
            if (!TryGetComponent(out LR2BodyRest rest)) rest = gameObject.AddComponent<LR2BodyRest>();
            rest.Slide = this;
            _legs = GetComponent<LR2Legs>();
            if (_legs != null) _legs.SlidePose = this;
            _eyeOnHips = soldier.ViewCamera.transform.IsChildOf(_hips);
        }

        private void OnDisable()
        {
            PutBack();
            Calm();
        }

        private void Calm()
        {
            _active = _haveLast = false;
            _over = -1f;
            Weight = 0f;
            _toFire = 0f;
        }

        private void LateUpdate()
        {
            _heldCount = 0;                             // Kinemation has written the pose since
            if (!_ready) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            if (_soldier.IsDead || _soldier.ReplayPoseBypass || _soldier.ViewCamera == null || _movement.State == SoldierMoveState.Rolling ||
                _bot != null && _bot.IsDistantOffscreenThrottled) { Calm(); return; }

            Transform eye = _soldier.ViewCamera.transform;
            eye.GetPositionAndRotation(out Vector3 eyeAt, out Quaternion look);
            Quaternion frame = Quaternion.Euler(0f, _soldier.Yaw, 0f), undo = Quaternion.Inverse(frame);
            // eye, gun and hands hang on the hips, which are late on their way up: their places are those without that
            Vector3 late = _active && _legs != null ? _legs.HipsLate : Vector3.zero;
            if (_eyeOnHips) eyeAt -= late;
            Vector3 root = transform.position, live = undo * (eyeAt - root);
            bool slides = _movement.SmoothSliding;
            if (!_active && !slides) { Remember(live, dt); return; }

            Quaternion back = Quaternion.Inverse(look);
            _gun.GetPositionAndRotation(out Vector3 gunAt, out Quaternion gunTurn);
            gunAt -= late;
            Vector3 gunLive = back * (gunAt - eyeAt);
            Quaternion gunLiveTurn = back * gunTurn;
            Quaternion kick = Quaternion.identity;
            Vector3 kickPlace = Vector3.zero;
            if (KeepKick && _soldier.ActiveFirearm is LR2Firearm firearm)
            {
                kick = firearm.RecoilNow;
                kickPlace = firearm.RecoilPlaceNow;
                gunLiveTurn *= Quaternion.Inverse(kick);
                gunLive -= gunLiveTurn * kickPlace;
            }
            if (!_active)
            {
                // from where the eye is and with the speed it has
                Vector3 way = _haveLast ? _lastWay : Vector3.zero, from = _haveLast ? _last : live;
                _active = true;
                // the eye of a bot is not where his head is: put under it at once, the head jumped 22 cm (film, 12-24)
                _neckFrom = undo * (_neck.position - eyeAt);
                _in = 0f;
                _side = new LR2Glide(from.x) { v = way.x };
                _top = from.y;
                _up = new LR2Glide(from.y) { v = Mathf.Min(way.y, 0f) };     // the step he was on carried him 10 cm up first
                _ahead = new LR2Glide(from.z) { v = way.z };
                _gunAt1 = _gunAt2 = gunLive;
                _gunTurn1 = _gunTurn2 = gunLiveTurn;
            }
            _over = slides && !_movement.SlideRising ? -1f : _over < 0f ? 0f : _over + dt;
            if (_soldier.IsProning && _over >= 0f) _over = Mathf.Max(_over, RiseSeconds);       // down again out of the get-up: hand over softly
            if (_over >= RiseSeconds + LeaveSeconds) { Calm(); Remember(live, dt); return; }

            Vector3 hips = undo * (_hips.position - root);
            Vector3 goal = new Vector3(Mathf.Clamp(hips.x, -0.15f, 0.15f), Mathf.Min(_top, Mathf.Max(EyeHeight, hips.y + OverHips)), Mathf.Clamp(hips.z + EyeAhead, -0.35f, 0.35f));
            if (_over >= 0f) goal = Vector3.Lerp(goal, live, Mathf.SmoothStep(0f, 1f, _over / RiseSeconds));
            float tau = _over >= 0f ? Mathf.Lerp(EyeTau, RiseTau, _over / 0.1f) : EyeTau;
            _side.Step(goal.x, tau, dt);
            _up.Step(goal.y, tau, dt);
            _ahead.Step(goal.z, tau, dt);
            if (LeadsUp && _over >= 0f)
            {
                float lags = hips.z + HeadLeads - _ahead.x;
                if (lags > 0f) _ahead.x += lags * Mathf.SmoothStep(0f, 1f, _over / 0.10f);
            }
            Weight = 1f - Mathf.SmoothStep(0f, 1f, (_over - RiseSeconds) / LeaveSeconds);
            Vector3 eyeTo = Vector3.Lerp(live, new Vector3(_side.x, _up.x, _ahead.x), Weight);
            Vector3 eyeNow = root + frame * eyeTo;

            _left.GetPositionAndRotation(out Vector3 leftAt, out Quaternion leftTurn);
            _right.GetPositionAndRotation(out Vector3 rightAt, out Quaternion rightTurn);
            leftAt -= late;
            rightAt -= late;
            for (int i = 0; i < _spineCount; i++) Hold(_spine[i]);
            Hold(_head); Hold(_gun); Hold(_left); Hold(_right);

            // the trunk: the neck on the line from the hips to its place under the eye, a share from each joint; the head keeps its look
            Quaternion headTurn = _head.rotation;
            float led = Mathf.SmoothStep(0f, 1f, (_in += dt) / NeckInSeconds);
            Vector3 neckTo = eyeNow + frame * Vector3.Lerp(_neckFrom, new Vector3(0f, -NeckDown, -NeckBack), led);
            for (int i = 0; i < _spineCount; i++)
            {
                Vector3 pivot = _spine[i].position;
                Quaternion turn = Quaternion.FromToRotation(_neck.position - pivot, neckTo - pivot);
                _spine[i].rotation = Quaternion.Slerp(Quaternion.identity, turn, Weight / (_spineCount - i)) * _spine[i].rotation;
            }
            _head.rotation = headTurn;
            Vector3 neck = undo * (_neck.position - root);      // the eye gives way to this neck, whichever trunk is drawn
            if (EvenSpine) Curve(neckTo, root, frame, undo, headTurn);
            float up = Mathf.Max(0f, neck.y + NeckLeastDown - eyeTo.y) * Weight * led, ahead = Mathf.Max(0f, neck.z + NeckLeastBack - eyeTo.z) * Weight * led;
            if (up > 0f || ahead > 0f)
            {
                _up.x += up;
                _ahead.x += ahead;
                eyeTo += new Vector3(0f, up, ahead);
                eyeNow = root + frame * eyeTo;
            }

            // the gun in front of the eye: its way there without the corners, and in the sight exactly as it is
            float a = 1f - Mathf.Exp(-dt / GunTau), loose = Weight * (1f - Mathf.Clamp01(_soldier.AimEased));
            _gunAt1 = Vector3.Lerp(_gunAt1, gunLive, a);
            _gunAt2 = Vector3.Lerp(_gunAt2, _gunAt1, a);
            _gunTurn1 = Quaternion.Slerp(_gunTurn1, gunLiveTurn, a);
            _gunTurn2 = Quaternion.Slerp(_gunTurn2, _gunTurn1, a);
            eye.position = eyeNow;
            Quaternion calm = Quaternion.Slerp(gunLiveTurn, _gunTurn2, loose);
            var shooter = _soldier.ActiveFirearm as LR2Firearm;
            bool fires = TurnsToFire && shooter != null && shooter.FiringNow;
            _toFire = Mathf.MoveTowards(_toFire, fires ? 1f : 0f, dt / (fires ? ToFireSeconds : FromFireSeconds));
            Vector3 gunNow = eyeNow + look * (Vector3.Lerp(gunLive, _gunAt2, loose) + calm * kickPlace);
            Quaternion gunNowTurn = look * (calm * kick);
            float turnIn = _toFire * Weight * (1f - Mathf.Clamp01(_soldier.AimEased));
            if (turnIn > 0f && shooter != null)
            {
                Vector3 barrel = look * calm * (Quaternion.Inverse(gunTurn) * shooter.Muzzle.forward);
                float off = Vector3.Angle(barrel, _soldier.AimDirection);
                if (off > SlideHoldsOff)
                    gunNowTurn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(barrel, _soldier.AimDirection), turnIn * (off - SlideHoldsOff) / off) * gunNowTurn;
            }
            Quaternion carried = gunNowTurn * Quaternion.Inverse(gunTurn);
            _gun.SetPositionAndRotation(gunNow, gunNowTurn);
            _left.SetPositionAndRotation(gunNow + carried * (leftAt - gunAt), carried * leftTurn);
            _right.SetPositionAndRotation(gunNow + carried * (rightAt - gunAt), carried * rightTurn);
            Remember(eyeTo, dt);
        }

        /// <summary>
        /// The trunk as one gentle curve from the hips to the neck. Each joint used to turn from where the clip had it, and the clip
        /// sits him with a bent back: the bends added up to a C with the chest thrown over. Now each piece gets its own direction.
        /// </summary>
        private void Curve(Vector3 neckTo, Vector3 root, Quaternion frame, Quaternion undo, Quaternion headTurn)
        {
            // the spine is the first of what Hold kept
            for (int i = 0; i < _spineCount; i++) _spine[i].localRotation = _held[i].r;
            Vector3 foot = _spine[0].position, to = undo * (neckTo - root);
            to.z = Mathf.Min(to.z, (undo * (foot - root)).z + NeckLeadMost);
            Vector3 way = (root + frame * to - foot).normalized, right = frame * Vector3.right;
            for (int i = 0; i < _spineCount; i++)
            {
                Transform next = i + 1 < _spineCount ? _spine[i + 1] : _neck;
                float along = _spineCount > 1 ? (float)i / (_spineCount - 1) - 0.5f : 0f;
                Vector3 aim = Quaternion.AngleAxis(along * SpineBend, right) * way;
                _spine[i].rotation = Quaternion.FromToRotation(next.position - _spine[i].position, aim) * _spine[i].rotation;
            }
            if (Weight < 1f)
                for (int i = 0; i < _spineCount; i++) _spine[i].localRotation = Quaternion.Slerp(_held[i].r, _spine[i].localRotation, Weight);
            _head.rotation = headTurn;
        }

        private void Remember(Vector3 at, float dt)
        {
            _lastWay = _haveLast ? Vector3.ClampMagnitude((at - _last) / dt, 3f) : Vector3.zero;
            _last = at;
            _haveLast = true;
        }

        private void Hold(Transform t)
        {
            t.GetLocalPositionAndRotation(out Vector3 p, out Quaternion r);
            _held[_heldCount++] = new Joint { t = t, p = p, r = r };
        }

        /// <summary>Gives the joints back the pose they had, before Kinemation reads the skeleton (LR2BodyRest).</summary>
        public void PutBack()
        {
            if (_heldCount == 0) return;
            if (_soldier != null && !_soldier.IsDead)
                for (int i = _heldCount - 1; i >= 0; i--)
                    if (_held[i].t != null) _held[i].t.SetLocalPositionAndRotation(_held[i].p, _held[i].r);
            _heldCount = 0;
        }
    }
}
