using System.Collections.Generic;
using System.Globalization;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    // 12-31, owner: "there are a few animation glitches". What his own eyes see while play has the gun somewhere else: a change of guns, the
    // quick knife, a gun out of a case, getting up from the ground. Gun and both arms are drawn as one piece from the way he held them.
    // Only the picture: the next frame every bone and the gun are where play left them (ViewBack), so the time of the change, the first
    // round and where it goes are untouched. -lr2NoKnifeRaise turns all of it off, -lr2NoSwapView, -lr2NoRiseView, -lr2NoKnifeArm a part.
    public sealed partial class LR2BodyLife
    {
        /// <summary>How a gun is held, as the eye sees it: the gun, the hands on it, the arms.</summary>
        private sealed class EyeHold
        {
            public bool ok, rough;                       // rough: this gun was never held still yet; the hands come from play
            public Vector3 at, lOn, rOn, lShoulder, rShoulder;
            public Quaternion turn, lOnTurn, rOnTurn;
            public readonly Quaternion[] arm = new Quaternion[6];

            public void Set(EyeHold a, EyeHold b, float w)
            {
                ok = true; rough = false;
                at = Vector3.Lerp(a.at, b.at, w); lOn = Vector3.Lerp(a.lOn, b.lOn, w); rOn = Vector3.Lerp(a.rOn, b.rOn, w);
                lShoulder = Vector3.Lerp(a.lShoulder, b.lShoulder, w); rShoulder = Vector3.Lerp(a.rShoulder, b.rShoulder, w);
                turn = Quaternion.Slerp(a.turn, b.turn, w); lOnTurn = Quaternion.Slerp(a.lOnTurn, b.lOnTurn, w); rOnTurn = Quaternion.Slerp(a.rOnTurn, b.rOnTurn, w);
                for (int i = 0; i < 6; i++) arm[i] = Quaternion.Slerp(a.arm[i], b.arm[i], w);
            }
        }

        private enum ViewMode { None, Lower, Raise, GetUp }

        private static readonly Dictionary<string, EyeHold> s_holds = new Dictionary<string, EyeHold>();      // by the kind of gun, for the first time a new one comes up
        private readonly Dictionary<LR2Firearm, EyeHold> _holds = new Dictionary<LR2Firearm, EyeHold>();
        private readonly EyeHold _shown = new EyeHold(), _from = new EyeHold(), _mixed = new EyeHold(), _rough = new EyeHold();        // as last drawn; where a way starts; a mixture
        private static readonly bool s_swapView = !LR2RunFlags.HasFlag("-lr2NoSwapView"), s_riseView = !LR2RunFlags.HasFlag("-lr2NoRiseView"),
                                     s_knifeArm = !LR2RunFlags.HasFlag("-lr2NoKnifeArm"), s_throwArm = !LR2RunFlags.HasFlag("-lr2NoThrowArm");

        private const float RiseMeet = 0.7f;              // the share of the way at which play's pose starts to count
        private const float GhostSeconds = 0.12f;         // the old gun goes down before one out of a case comes up
        private const float GetUpSeconds = 0.62f;
        private ViewMode _mode;
        private float _viewFor, _viewSeconds, _viewShare, _viewAt, _equippedAt = -10f;
        private int _viewFrame = -10;
        private LR2Item _viewItem;
        private bool _viewWasGun, _viewSwitched, _viewLay, _viewShort;
        private float _viewRan;
        private GameObject _ghost;
        private readonly List<Mesh> _ghostMeshes = new List<Mesh>();

        private bool LiesInView => _soldier.IsProning && _soldier.Movement != null && !_soldier.IsDead && (_soldier.IsLocalPlayer || _soldier.IsViewedFirstPerson) &&
                                   !LR2.World.KillcamDirector.IsPlaying && LR2.World.PoseReplayDriver.Instance == null &&
                                   _soldier.Movement.State != SoldierMoveState.Rolling && _soldier.Movement.State != SoldierMoveState.Mantling;

        private Transform Arm(int i) => i == 0 ? _lUp : i == 1 ? _lLow : i == 2 ? _lHand : i == 3 ? _rUp : i == 4 ? _rLow : _rHand;

        private void DropView()
        {
            _mode = ViewMode.None;
            _viewItem = null;
            _viewWasGun = _viewSwitched = _viewLay = false;
            _shown.ok = false;
            DropGhost();
        }

        private void DropGhost()
        {
            if (_ghost != null) Object.Destroy(_ghost);
            _ghost = null;
            for (int i = 0; i < _ghostMeshes.Count; i++) Object.Destroy(_ghostMeshes[i]);
            _ghostMeshes.Clear();
        }

        /// <summary>The gun has been held quietly for a while: this is how it comes up the next time.</summary>
        private void RememberHold(LR2Firearm gun, Transform eye, Vector3 lAt, Quaternion lTurn, Vector3 rAt, Quaternion rTurn)
        {
            if (_mode != ViewMode.None || Time.time - _equippedAt < 1.1f || _soldier.IsProning) return;
            if (!_holds.TryGetValue(gun, out var h)) { _holds[gun] = h = new EyeHold(); s_holds[gun.DisplayName] = h; }
            Read(h, eye, gun.transform, lAt, lTurn, rAt, rTurn);
        }

        private void Read(EyeHold h, Transform eye, Transform gun, Vector3 lAt, Quaternion lTurn, Vector3 rAt, Quaternion rTurn)
        {
            gun.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
            Quaternion ofGun = Quaternion.Inverse(turn), ofEye = Quaternion.Inverse(eye.rotation);
            h.ok = true; h.rough = false;
            h.at = eye.InverseTransformPoint(at); h.turn = ofEye * turn;
            h.lOn = ofGun * (lAt - at); h.rOn = ofGun * (rAt - at);
            h.lOnTurn = ofGun * lTurn; h.rOnTurn = ofGun * rTurn;
            for (int i = 0; i < 6; i++) h.arm[i] = ofEye * Arm(i).rotation;
            h.lShoulder = eye.InverseTransformPoint(_lUp.position); h.rShoulder = eye.InverseTransformPoint(_rUp.position);
        }

        /// <summary>After everything that draws his view: what this frame shows, for a way that begins in the next one.</summary>
        private void Remember(LR2Item item)
        {
            var cam = _soldier.ViewCamera;
            if (_viewFrame != Time.frameCount || cam == null || item == null || _ghost != null) return;
            _lHand.GetPositionAndRotation(out Vector3 l, out Quaternion lTurn);
            _rHand.GetPositionAndRotation(out Vector3 r, out Quaternion rTurn);
            Read(_shown, cam.transform, item.transform, l, lTurn, r, rTurn);
        }

        private EyeHold HoldOf(LR2Firearm gun)
        {
            if (_holds.TryGetValue(gun, out var h) || s_holds.TryGetValue(gun.DisplayName, out h)) return h;
            bool heavy = gun.Special != null && gun.Definition != null && gun.Definition.holdOffset != Vector3.zero;
            // never held still yet: filled anew, the throw asks for it in every frame
            _rough.ok = _rough.rough = true;
            _rough.turn = Quaternion.identity;
            _rough.at = gun.IsSidearm ? new Vector3(0.033f, -0.113f, 0.212f) : new Vector3(0.056f, -0.088f, 0.217f) + (heavy ? gun.Definition.holdOffset + new Vector3(-0.01f, -0.02f, 0.05f) : Vector3.zero);      // measured
            return _rough;
        }

        private EyeHold _raised;

        /// <summary>True when gun and arms are drawn here this frame.</summary>
        private bool OwnView(float dt, LR2Item item, LR2Firearm gun)
        {
            var cam = _soldier.ViewCamera;
            dt = Mathf.Min(dt, Time.time - _viewAt);          // the body was not posed while he lay: its clock has all of that in it
            _viewAt = Time.time;
            if (!s_raise || !s_gestures || cam == null || item == null) { DropView(); return false; }
            if (LR2Execution.IsAttacker(_soldier))
            {
                // the kill has its own view; but the gun that comes back after it comes up as after any knife: it stood there in one picture, sank and came up again
                DropView();
                _viewItem = item;
                _viewFrame = Time.frameCount;
                return false;
            }
            if (Time.frameCount - _viewFrame > 6) DropView();
            _viewFrame = Time.frameCount;
            Transform eye = cam.transform;
            bool lies = _soldier.IsProning, quick = _soldier.IsQuickMelee, switching = _soldier.IsSwitchingWeapon;

            if (!ReferenceEquals(item, _viewItem))
            {
                DropGhost();
                _equippedAt = Time.time;
                _mode = ViewMode.None;
                if (gun != null && !ReferenceEquals(_viewItem, null) && (s_swapView || _viewItem is LR2Melee && !gun.IsSidearm))
                {
                    _mode = ViewMode.Raise;
                    _viewFor = 0f;
                    _raised = HoldOf(gun);
                    _viewSeconds = gun.Definition != null ? Mathf.Clamp(gun.Definition.equipTime, 0.15f, 0.7f) : 0.4f;
                    // the guns changed with no way down before it (out of a case, or a case gun that is empty): the old one is still shown going
                    if (_viewWasGun && (!_viewSwitched || _viewShare < 0.7f) && _viewItem != null && _shown.ok)
                    {
                        int had = _baked.Count;
                        _ghost = Picture((LR2Firearm) _viewItem);
                        _ghostMeshes.AddRange(_baked.GetRange(had, _baked.Count - had));
                        _baked.RemoveRange(had, _baked.Count - had);
                        _from.Set(_shown, _shown, 0f);
                    }
                }
            }
            else if (switching && gun != null && _mode != ViewMode.Lower && _shown.ok && (quick ? _mode == ViewMode.Raise || !gun.IsSidearm : s_swapView))      // a rifle sank only until its sight stood at the lower edge, then it was gone
            {
                DropGhost();
                _mode = ViewMode.Lower;
                _viewShort = quick;
                _viewRan = _soldier.SprintShare;
                _from.Set(_shown, _shown, 0f);
            }
            else if (s_riseView && _viewLay && !lies && gun != null && !switching && _mode != ViewMode.GetUp && _ghost == null && _shown.ok)
            {
                _mode = ViewMode.GetUp;
                _viewFor = 0f;
                _from.Set(_shown, _shown, 0f);
                _raised = HoldOf(gun);
                if (_raised.rough || _soldier.AimBlend > 0.3f) _raised = null;
            }
            _viewItem = item;
            _viewWasGun = gun != null;
            _viewSwitched = switching;
            _viewShare = _soldier.SwitchShare;
            _viewLay = lies;
            if (lies) _laidAt = Time.time;

            if (_mode == ViewMode.Lower && !switching) _mode = ViewMode.None;
            switch (_mode)
            {
                case ViewMode.Lower: LowerInView(eye, item, gun); break;
                case ViewMode.Raise: RaiseInView(dt, eye, item, gun); break;
                case ViewMode.GetUp: GetUpInView(dt, eye, item, gun); break;
                default: if (item is LR2Melee knife && KnifeInView(dt, eye, knife, quick, switching)) return true; return quick && gun == null ? s_knifeArm && ArmDownInView(eye, item) : ThrowInView(eye, item, gun) || RunArmInView(eye, gun);
            }
            if (s_trace != null)
            {
                Vector3 now = eye.InverseTransformPoint(item.transform.position);
                s_trace.WriteLine(string.Format(CultureInfo.InvariantCulture, "view_{0} {1} for {2:F3} drawn {3:F3} {4:F3} {5:F3} canfire {6}",
                    _mode, Time.frameCount, _viewFor, now.x, now.y, now.z, gun.CanFire ? 1 : 0));
            }
            return _viewOn;
        }

        // ---- the ways, metres and degrees in the space of the eye

        /// <summary>How far down a gun is out of the picture: a pistol soon, a big gun that is held far out later.</summary>
        private static float DropOf(LR2Firearm gun, EyeHold h) => gun.IsSidearm ? 0.15f : 0.25f + Mathf.Clamp(h.at.z - 0.24f, 0f, 0.2f) * 0.6f;

        // He drops it: the muzzle dips, the gun rolls to the middle and is gone at the moment the guns change. It was out of the picture after half
        // of that time, and the next one waited below as long again: a third of a second and more with nothing in the hands.
        private void LowerInView(Transform eye, LR2Item item, LR2Firearm gun)
        {
            float u = _soldier.SwitchShare, way = Mathf.Pow(u, _viewShort ? 1f : Mathf.Lerp(1.6f, 3f, _viewRan));       // running, it is carried low and was gone at half of the time
            DrawHold(eye, item, item.transform, _from, new Vector3(-0.03f, -DropOf(gun, _from) - (_viewShort ? 0.08f : 0f), -0.02f) * way, Quaternion.Euler(13f * way, -14f * way, 12f * way), 0f);
        }

        // It comes up from under the picture at once, canted, both hands on it, fast first; near the end it goes over into the gun as play has it,
        // by the moment it can fire.
        private void RaiseInView(float dt, Transform eye, LR2Item item, LR2Firearm gun)
        {
            if (_ghost != null)
            {
                _viewFor += dt;
                float g = Mathf.Clamp01(_viewFor / GhostSeconds), gone = Mathf.Pow(g, 1.4f);
                if (g < 1f)
                {
                    DrawHold(eye, item, _ghost.transform, _from, new Vector3(-0.03f, -0.3f, -0.02f) * gone, Quaternion.Euler(13f * gone, -14f * gone, 12f * gone), 0f);
                    return;
                }
                DropGhost();
                _viewFor = 0f;
                _viewSeconds = Mathf.Max(0.15f, _viewSeconds - GhostSeconds);
            }
            // anything that takes the gun elsewhere gets it there at once; keys held while it cannot fire yet do not hurry it
            bool hurry = _soldier.IsReloading || _soldier.IsThrowingGrenade || !s_fix && (_soldier.IsAiming || _soldier.IsSprinting || gun.FiringNow);
            _viewFor += dt / (hurry ? 0.07f : _viewSeconds);
            if (_viewFor >= 1f) { _mode = ViewMode.None; return; }
            bool pistol = gun.IsSidearm;
            float u = _viewFor, left = Mathf.Pow(1f - u, pistol ? 3f : 2.5f), own = Smooth((u - RiseMeet) / (1f - RiseMeet));
            DrawHold(eye, item, item.transform, _raised, new Vector3(0.02f, -DropOf(gun, _raised), -0.02f) * left, Quaternion.Euler((pistol ? 14f : 3f) * left, -12f * left, 24f * left), own);
        }

        // Getting up, the body's clip takes the arms for half a second: the gun swung across the picture from the left with the whole sleeve.
        // He keeps it before him; it dips as he pushes himself off the ground and comes back to where it is held.
        private void GetUpInView(float dt, Transform eye, LR2Item item, LR2Firearm gun)
        {
            // whatever he does next waits for the clip to let go of the arms: hurried along, a reload showed both empty hands over the gun
            _viewFor += dt / (_soldier.IsThrowingGrenade ? 0.3f : GetUpSeconds);
            if (_viewFor >= 1f) { _mode = ViewMode.None; return; }
            float u = _viewFor, own = Mathf.Max(Smooth((u - RiseMeet) / (1f - RiseMeet)), Smooth(_soldier.AimBlend * 1.4f - 0.3f));
            var h = _from;
            if (_raised != null) { _mixed.Set(_from, _raised, Smooth(u / 0.4f)); h = _mixed; }
            float dip = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.8f));
            dip *= dip;             // it starts softly: the gun fell by 2.6 cm in the first picture
            // rounds fired meanwhile (they may be) are seen in the gun
            Quaternion kick = gun.RecoilKickRotation;
            DrawHold(eye, item, item.transform, h, new Vector3(-0.008f, -0.05f, -0.012f) * dip, Quaternion.Euler(5f * dip, -3f * dip, 9f * dip) * kick, own);
        }

        // With the gun away the left arm swung past the lens on its way up from far below: for a frame or two a third of the picture was sleeve.
        // It starts low and to the side and comes up as the guard only when that is over.
        // The fist with the quick knife stood in the picture, big, from one frame to the next: it comes up from the lower right in the first five hundredths.
        private bool ArmDownInView(Transform eye, LR2Item item)
        {
            float w = 1f - Smooth((Time.time - _equippedAt - 0.13f) / 0.10f);
            float below = Mathf.Pow(1f - Mathf.Clamp01((Time.time - _equippedAt) / 0.085f), 1.4f);
            if (w <= 0f && below <= 0f) return false;
            _views = 0;
            if (below > 0f)
            {
                for (int i = 3; i < 6; i++) ViewKeepBone(Arm(i));
                ViewKeepBone(item.transform);
                item.transform.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
                Vector3 off = eye.TransformVector(new Vector3(0.06f, -0.22f, 0.03f) * below);
                if (_soldier.IsProning)
                {
                    // lying, play's own knife stands high beside the head for two frames and then falls: it may not be over the way up
                    Vector3 seen = eye.InverseTransformPoint(at + off);
                    float top = Mathf.Lerp(-0.36f, -0.12f, (Time.time - _equippedAt) / 0.085f);
                    if (seen.y > top) off = eye.TransformPoint(new Vector3(seen.x, top, seen.z)) - at;
                }
                _rUp.position += off;
                item.transform.SetPositionAndRotation(at + off, turn);        // last: it hangs under the right hand
            }
            ViewKeepBone(_lUp);
            Vector3 to = eye.TransformPoint(new Vector3(-0.30f, -0.45f, -0.10f)), low = eye.TransformPoint(new Vector3(-0.45f, -0.80f, 0.05f));
            Vector3 along = _lHand.position - _lUp.position;
            _lUp.position = Vector3.Lerp(_lUp.position, to, w);
            if (along.sqrMagnitude > 1e-6f) _lUp.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(along, low - to), w) * _lUp.rotation;
            ViewDone();
            return true;
        }

        // With a pistol the throwing arm was drawn back beside the head, out of the picture, until the grenade was off: two pictures of a hand, then
        // a grenade out of nowhere. Drawn, the hand leaves the gun downwards, comes up with the grenade before the eye, throws and falls away. The arm keeps the
        // bend it has at the gun: on the clip's own way the elbow went through the lens. The grenade starts where play has the hand, as it did.
        private bool ThrowInView(Transform eye, LR2Item item, LR2Firearm gun)
        {
            if (!s_throwArm || gun == null || !gun.IsSidearm || !_soldier.IsThrowingGrenade) return false;
            float t = _soldier.ThrowElapsed, left = _soldier.ThrowReleaseSeconds - t;
            if (left < -0.28f || _soldier.ThrowReleaseSeconds < 0.25f) return false;
            var h = HoldOf(gun);
            if (h.rough) return false;
            float w = Smooth(t / 0.05f) * (1f - Smooth((-left - 0.18f) / 0.10f)), down = Smooth(t / 0.13f), up = Smooth((0.24f - left) / 0.13f), back = Smooth((0.10f - left) / 0.06f) * (1f - Smooth((0.02f - left) / 0.05f)),
                  on = Smooth((0.02f - left) / 0.06f), gone = Smooth((-left - 0.06f) / 0.12f);
            Vector3 hold = h.at + h.turn * h.lOn, at = Vector3.Lerp(Vector3.Lerp(hold, new Vector3(-0.17f, -0.38f, 0.20f), down), new Vector3(-0.115f, -0.165f, 0.33f), up);
            at += new Vector3(-0.01f, 0.015f, -0.05f) * back + new Vector3(0.045f, 0.01f, 0.09f) * on + new Vector3(-0.05f, -0.34f, -0.12f) * gone;
            _views = 0;
            for (int i = 0; i < 3; i++) ViewKeepBone(Arm(i));
            _lHand.GetPositionAndRotation(out Vector3 was, out Quaternion turn);
            Vector3 shoulder = eye.TransformPoint(h.lShoulder + new Vector3(-0.05f, -0.04f, 0f) * down);
            _lUp.position = Vector3.Lerp(_lUp.position, shoulder, w);
            for (int i = 0; i < 2; i++) Arm(i).rotation = Quaternion.Slerp(Arm(i).rotation, eye.rotation * h.arm[i], w);
            Quaternion held = eye.rotation * Quaternion.Euler(-12f * up - 14f * back + 38f * on, 0f, 0f) * h.turn * h.lOnTurn;
            RetargetProxy.Solve(_lUp, _lLow, _lHand, Vector3.Lerp(was, eye.TransformPoint(at), w), Quaternion.Slerp(turn, held, w), 1f);
            if (s_trace != null)
            {
                Vector3 p = eye.InverseTransformPoint(was), q = eye.InverseTransformPoint(_lHand.position);
                s_trace.WriteLine(string.Format(CultureInfo.InvariantCulture, "view_Throw left {0:F3} play {1:F3} {2:F3} {3:F3} drawn {4:F3} {5:F3} {6:F3}", left, p.x, p.y, p.z, q.x, q.y, q.z));
            }
            ViewDone();
            return true;
        }

        // Running with a pistol the free arm swings. Right after a change of guns it swung 14 cm before the lens: a third of the picture was sleeve.
        private const float RunArmNear = 0.30f, RunArmHigh = -0.17f;
        private Vector3 RunArmOff(Transform eye, LR2Firearm gun)
        {
            if (gun == null || !gun.IsSidearm || _soldier.IsReloading || _soldier.IsThrowingGrenade) return Vector3.zero;
            float w = _soldier.SprintShare;
            if (w <= 0.001f) return Vector3.zero;
            Vector3 p = eye.InverseTransformPoint(_lHand.position);
            return eye.rotation * new Vector3(0f, -Over(p.y - RunArmHigh, 0.02f), Over(RunArmNear - p.z, 0.02f)) * w;
        }

        private bool RunArmInView(Transform eye, LR2Firearm gun)
        {
            Vector3 off = RunArmOff(eye, gun);
            if (off.sqrMagnitude < 1e-7f) return false;
            _views = 0;
            for (int i = 0; i < 3; i++) ViewKeepBone(Arm(i));
            _lUp.position += off;
            ViewDone();
            return true;
        }

        // ---- a hand that works a part of the gun which the clips know nothing of: the sniper's bolt, the revolver's cylinder.
        // For soldiers seen from outside; in his own view LR2RosterMotion moves gun and hands itself

        private static readonly bool s_partHands = !LR2RunFlags.HasFlag("-lr2NoPartHands");
        private LR2Firearm _workGun;
        private LR2.Weapons.Roster.LR2RosterMotion _work;
        private Transform _rKnuckle, _lKnuckle;

        private LR2.Weapons.Roster.LR2RosterMotion WorkOf(LR2Firearm gun)
        {
            if (!ReferenceEquals(gun, _workGun)) { _workGun = gun; _work = gun != null ? gun.GetComponent<LR2.Weapons.Roster.LR2RosterMotion>() : null; }
            return _work;
        }

        private bool Works(LR2Firearm gun, out Vector3 at, out float share, out bool left)
        {
            at = default; share = 0f; left = false;
            return s_partHands && WorkOf(gun) != null && _work.HandAt(out at, out share, out left);
        }

        private void WorkHand(LR2Item item, LR2Firearm gun, Vector3 at, float share, bool left)
        {
            if (_rKnuckle == null) { _rKnuckle = _mirror.GetVisualBone(HumanBodyBones.RightMiddleProximal); _lKnuckle = _mirror.GetVisualBone(HumanBodyBones.LeftMiddleProximal); }
            Transform up = left ? _lUp : _rUp, low = left ? _lLow : _rLow, hand = left ? _lHand : _rHand, knuckle = left ? _lKnuckle : _rKnuckle;
            if (knuckle == null) return;
            item.transform.GetPositionAndRotation(out Vector3 gunAt, out Quaternion gunTurn);
            hand.GetPositionAndRotation(out Vector3 was, out Quaternion turn);
            Vector3 fist = (knuckle.position - was) * 1.1f;
            Quaternion roll = Quaternion.AngleAxis((left ? 20f : -28f) * share, gunTurn * Vector3.forward);
            // the left hand stays turned as it holds this gun from below; the reload clip turns it over the top
            if (left && (_holds.TryGetValue(gun, out var h) || s_holds.TryGetValue(gun.DisplayName, out h)) && h.ok)
                roll = roll * Quaternion.Slerp(Quaternion.identity, gunTurn * h.lOnTurn * Quaternion.Inverse(turn), share);
            // off the grip to the side first, not through the gun
            Vector3 aside = gunTurn * Vector3.right * ((left ? -0.03f : 0.03f) * Mathf.Sin(Mathf.PI * share));
            RetargetProxy.Solve(up, low, hand, Vector3.Lerp(was, at - roll * fist, share) + aside, roll * turn, 1f);
            item.transform.SetPositionAndRotation(gunAt, gunTurn);          // it hangs under the right hand
            if (left) _work.HoldLoader(hand.position + roll * fist);
        }

        private LR2Item _fxItem;
        private LR2.FX.LR2GunFx _fx;

        /// <summary>The chain on the gun hangs free in the world: it has to be where the gun is drawn.</summary>
        private void FxFollows(LR2Item item)
        {
            if (!ReferenceEquals(item, _fxItem) || _fx == null) { _fxItem = item; _fx = item.GetComponent<LR2.FX.LR2GunFx>(); }
            if (_fx != null) _fx.FollowDrawn();
        }

        private void ViewDone()
        {
            for (int i = 0; i < _views; i++) _view[i].t.GetLocalPositionAndRotation(out _view[i].lp, out _view[i].lr);
            _viewOn = true;
        }

        /// <summary>Gun and arms as in <paramref name="h"/>, moved and canted as one piece; <paramref name="own"/>: how far play's own pose counts.
        /// <paramref name="held"/> may be the picture of another gun; then the real one is out of sight below.</summary>
        private void DrawHold(Transform eye, LR2Item item, Transform held, EyeHold h, Vector3 move, Quaternion cant, float own)
        {
            Vector3 lowAt = h.at + move;
            item.transform.GetPositionAndRotation(out Vector3 playAt, out Quaternion playTurn);
            Quaternion ofPlay = Quaternion.Inverse(playTurn), seen = eye.rotation * cant;
            Vector3 lOn = ofPlay * (_lHand.position - playAt), rOn = ofPlay * (_rHand.position - playAt);
            Quaternion lOnTurn = ofPlay * _lHand.rotation, rOnTurn = ofPlay * _rHand.rotation;
            _views = 0;
            for (int i = 0; i < 6; i++) ViewKeepBone(Arm(i));
            ViewKeepBone(item.transform);
            if (held != item.transform) item.transform.position = eye.TransformPoint(new Vector3(0f, -1.5f, -0.5f));
            Vector3 to = Vector3.Lerp(eye.TransformPoint(lowAt), playAt, own);
            Quaternion turn = Quaternion.Slerp(seen * h.turn, playTurn, own);
            Quaternion went = turn * ofPlay;
            for (int i = 0; i < 6; i++)
            {
                var bone = Arm(i);
                if (h.rough)
                {
                    if (i == 0 || i == 3) bone.SetPositionAndRotation(to + went * (bone.position - playAt), went * bone.rotation);
                    continue;
                }
                if (i == 0 || i == 3)
                {
                    Vector3 shoulder = lowAt + cant * ((i == 0 ? h.lShoulder : h.rShoulder) - h.at);
                    bone.position = Vector3.Lerp(eye.TransformPoint(shoulder), bone.position, own);
                }
                bone.rotation = Quaternion.Slerp(seen * h.arm[i], bone.rotation, own);
            }
            // never held yet: play's hand is still on its way and went through the gun; it comes from below
            if (h.rough && !(item is LR2Firearm f && f.IsSidearm)) lOn += new Vector3(-0.02f, -0.11f, 0f) * (1f - own);
            if (!h.rough)
            {
                lOn = Vector3.Lerp(h.lOn, lOn, own); rOn = Vector3.Lerp(h.rOn, rOn, own);
                lOnTurn = Quaternion.Slerp(h.lOnTurn, lOnTurn, own); rOnTurn = Quaternion.Slerp(h.rOnTurn, rOnTurn, own);
            }
            RetargetProxy.Solve(_rUp, _rLow, _rHand, to + turn * rOn, turn * rOnTurn, 1f);
            RetargetProxy.Solve(_lUp, _lLow, _lHand, to + turn * lOn, turn * lOnTurn, 1f);
            _lUp.position += RunArmOff(eye, item as LR2Firearm);     // from where it is drawn now, not from where play has it
            held.SetPositionAndRotation(to, turn);             // last: it hangs under the right hand
            FxFollows(item);
            ViewDone();
        }
    }
}
