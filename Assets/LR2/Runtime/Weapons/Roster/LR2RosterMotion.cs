using Demo.Scripts.Runtime.AttachmentSystem;
using LR2.Audio;
using LR2.Characters;
using LR2.Weapons.Special;
using UnityEngine;
using G = LR2.Weapons.Special.LR2SpecialGunGeo;

namespace LR2.Weapons.Roster
{
    /// <summary>
    /// The moving parts of a roster gun and the hand work that goes with them: the shotgun's and the machine gun's charging
    /// handle slam back, the bolt rifle's bolt is drawn and closed by the right hand between rounds, the revolver's cylinder
    /// turns one chamber with each round. Seen through its owner's eyes the revolver swings its cylinder out, drops six cases
    /// and takes a speed loader, and the machine gun opens its feed cover, changes the box and lays a new belt: the hands follow
    /// (SightPivotLink script values). Times of the reloads are shares of the gun's own reload, so nothing fires sooner or later.
    /// On a soldier seen from outside the bolt and the revolver are worked too: <see cref="HandAt"/> tells LR2BodyLife where the
    /// drawn hand has to be.
    /// </summary>
    public sealed class LR2RosterMotion : MonoBehaviour
    {
        /// <summary>The pieces of the model that move.</summary>
        public struct Parts
        {
            public Transform moving, magazine, cover, belt, rounds;
        }

        private LR2Firearm _gun;
        private RosterGun _kind;
        private Parts _parts;
        private Vector3 _rest, _magRest, _knob;
        private float _travel, _seen, _turn, _turnTo, _open;
        private bool _sounded;

        // the hand work: where the wrists rest on the gun (gun frame), and the script that is running
        private Transform _leftBone, _rightBone;
        private Vector3 _leftRest, _rightRest;
        private bool _restKnown;
        private float _quietSince, _weight, _lastU;
        private Vector3 _turnNow, _moveNow, _leftNow, _rightNow;

        // the speed loader and the ejector rod are pieces of the gun from the start, so that a written reload can find them; they are seen in a reload only
        private Transform _loader, _loaderDrum, _loaderTips, _ejector;
        private bool _loaderShown;
        private bool _loaderHeld;       // the written reload had the loader in the picture when last asked
        private bool _dropped, _wasScripting;
        private Transform[] _sights;
        private Vector3[] _sightPos;
        private Quaternion[] _sightRot;

        private static readonly Vector3 CoverHinge = new Vector3(0f, 0.030f, 0.064f);

        public void Initialize(LR2Firearm gun, RosterGun kind, Parts parts, LR2RosterMeshes.Model model)
        {
            _gun = gun;
            _kind = kind;
            _parts = parts;
            _travel = model.travel;
            if (parts.moving != null) _rest = parts.moving.localPosition;
            if (parts.magazine != null) _magRest = parts.magazine.localPosition;
            if (kind == RosterGun.BoltRifle && parts.moving != null && model.moving != null) _knob = Rightmost(model.moving.mesh);
            if (kind == RosterGun.Revolver || kind == RosterGun.Lmg) gun.ScriptedReload = true;
            _seen = gun.ShotSeenAt;
            if (kind == RosterGun.Revolver && parts.moving != null) { MakeEjector(); MakeLoader(); }
        }

        /// <summary>A written reload begins: bolt, handle and cylinder are where they belong, also when the last shot is not over yet.</summary>
        internal void PartsHome()
        {
            if (_parts.moving == null) return;
            _turn = _turnTo;
            _parts.moving.SetLocalPositionAndRotation(_rest, _kind == RosterGun.Revolver ? Quaternion.Euler(0f, 0f, _turn) : Quaternion.identity);
            _dropped = false;
        }

        /// <summary>The knob of the bolt handle: the point of the bolt that sticks out furthest to the right.</summary>
        private static Vector3 Rightmost(Mesh mesh)
        {
            var v = mesh.vertices;
            float max = float.MinValue;
            foreach (var p in v) if (p.x > max) max = p.x;
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var p in v) if (p.x > max - 0.006f) { sum += p; n++; }
            return n > 0 ? sum / n : Vector3.zero;
        }

        private void OnDisable()
        {
            if (_parts.moving != null)
            {
                if (_kind != RosterGun.Revolver) _parts.moving.localPosition = _rest;
                if (_kind == RosterGun.BoltRifle) _parts.moving.localRotation = Quaternion.identity;
            }
            _weight = 0f;
            RestoreReload();
        }

        private void LateUpdate()
        {
            if (_gun == null) return;
            float at = _gun.ShotSeenAt;
            if (at > _seen + 0.001f)
            {
                _seen = at;
                _sounded = false;
                _turnTo += 60f;
            }
            float t = Time.time - _seen;
            var owner = _gun.Owner;
            bool viewed = owner != null && owner.IsViewedFirstPerson && !owner.IsDead;
            if (viewed) TrackHands(owner, t);

            bool scripting = false;
            if (_gun.ReloadWritten)
            {
                // the written reload moves the parts and the hands
                if (_kind == RosterGun.Revolver && _parts.moving != null) { _turn = _turnTo; RevolverWritten(); }
                _wasScripting = false;
                // the last shot's work on the bolt, if it was not over yet, fades out under the reload
                _weight = Mathf.MoveTowards(_weight, 0f, Time.deltaTime / 0.18f);
                Lend(viewed);
                _quietSince = Time.time;
                return;
            }
            if (_loaderShown && !_wasScripting) ShowLoader(false, false);
            switch (_kind)
            {
                case RosterGun.Revolver:
                    _turn = Mathf.MoveTowards(_turn, _turnTo, Time.deltaTime * 700f);
                    if (_parts.moving != null) _parts.moving.localRotation = Quaternion.Euler(0f, 0f, _turn);
                    if (viewed && _gun.IsReloading) { RevolverReload(_gun.ReloadDisplayProgress); scripting = true; }
                    else if (!viewed && _gun.IsReloading && owner != null && !owner.IsDead) { RevolverFromOutside(_gun.ReloadDisplayProgress); scripting = true; }
                    break;
                case RosterGun.BoltRifle:
                    Bolt(t);
                    if (viewed && !_gun.IsReloading && t < 1.34f && _restKnown) { BoltHand(t); scripting = true; }
                    break;
                case RosterGun.Lmg:
                    Handle(t);
                    if (viewed && _gun.IsReloading) { BeltReload(_gun.ReloadDisplayProgress); scripting = true; }
                    break;
                default:
                    Handle(t);
                    break;
            }

            if (scripting) { _weight = 1f; _wasScripting = true; }
            else
            {
                // a reload that was broken off: the hands ease home, the parts are back at once
                if (_wasScripting) { _wasScripting = false; RestoreReload(); }
                _weight = Mathf.MoveTowards(_weight, 0f, Time.deltaTime / 0.18f);
            }
            Lend(viewed);
        }

        /// <summary>Turn of the gun and ways of the hands go to the layer that draws them.</summary>
        private void Lend(bool viewed)
        {
            var link = _gun.SightPivot;
            if (link != null && viewed && _weight > 0f)
            {
                float w = Mathf.SmoothStep(0f, 1f, _weight);
                link.scriptFrame = Time.frameCount;
                link.scriptTurn = _turnNow * w;
                link.scriptMove = _moveNow * w;
                link.scriptLeft = _leftNow * w;
                link.scriptRight = _rightNow * w;
            }
        }

        /// <summary>Where the wrists are on the gun while nothing is being done to it.</summary>
        private void TrackHands(Characters.SoldierController owner, float sinceShot)
        {
            if (_leftBone == null || _rightBone == null)
            {
                _leftBone = LR2Bones.Get(owner.Animator, HumanBodyBones.LeftHand);
                _rightBone = LR2Bones.Get(owner.Animator, HumanBodyBones.RightHand);
                if (_leftBone == null || _rightBone == null) return;
            }
            bool quiet = _weight <= 0f && !_gun.IsReloading && sinceShot > 0.15f && !owner.IsSprinting;
            if (!quiet) { _quietSince = Time.time; return; }
            if (Time.time - _quietSince < 0.15f && _restKnown) return;
            Vector3 l = transform.InverseTransformPoint(_leftBone.position), r = transform.InverseTransformPoint(_rightBone.position);
            // a hand that is far from the gun is doing something else (a throw, the knife)
            if (l.sqrMagnitude > 0.4f || r.sqrMagnitude > 0.4f) return;
            float k = _restKnown ? 1f - Mathf.Exp(-8f * Time.deltaTime) : 1f;
            _leftRest = Vector3.Lerp(_leftRest, l, k);
            _rightRest = Vector3.Lerp(_rightRest, r, k);
            _restKnown = true;
        }

        // ------------------------------------------------------------------ between shots
        private void Handle(float t)
        {
            if (_parts.moving == null) return;
            float back = t < 0.025f ? t / 0.025f : 1f - Mathf.Clamp01((t - 0.025f) / 0.055f);
            _parts.moving.localPosition = _rest + new Vector3(0f, 0f, -_travel * Mathf.Clamp01(back));
        }

        private static void BoltAt(float t, out float up, out float back)
        {
            up = Ease(t, 0.30f, 0.42f) - Ease(t, 1.02f, 1.15f);
            back = Ease(t, 0.42f, 0.62f) - Ease(t, 0.80f, 1.02f);
        }

        /// <summary>Up, back, forward, down: from 0.3 s to 1.15 s of the 1.43 s between rounds.</summary>
        private void Bolt(float t)
        {
            if (_parts.moving == null) return;
            BoltAt(t, out float up, out float back);
            _parts.moving.localRotation = Quaternion.Euler(0f, 0f, 55f * up);
            _parts.moving.localPosition = _rest + new Vector3(0f, 0f, -_travel * back);
            if (!_sounded && t > 0.36f && t < 0.6f)
            {
                _sounded = true;
                var a = _gun.Definition != null ? _gun.Definition.audio : null;
                var owner = _gun.Owner;
                if (a != null && a.boltCharge != null && a.boltCharge.IsValid)
                    LR2Audio.PlayAt(a.boltCharge, _parts.moving.position, owner != null && owner.IsHeardFirstPerson ? 0.85f : 0.5f);
            }
        }

        /// <summary>The right hand leaves the grip, takes the knob, works it and goes back.</summary>
        private void BoltHand(float t)
        {
            float reach = Ease(t, 0.16f, 0.31f) - Ease(t, 1.16f, 1.33f);
            Vector3 knob = _parts.moving.localPosition + _parts.moving.localRotation * _knob;
            Vector3 wrist = knob + new Vector3(0.030f, -0.048f, -0.058f);     // from below and outside, as a hand closes on a knob
            _rightNow = (wrist - _rightRest) * reach;
            _leftNow = Vector3.zero;
            float hip = 1f - _gun.AdsEased;     // the scope's picture goes with the rifle: while aiming it stays where it is
            float pull = Ease(t, 0.42f, 0.62f) - Ease(t, 0.62f, 0.80f), push = Ease(t, 0.86f, 1.02f) - Ease(t, 1.02f, 1.18f);
            _turnNow = new Vector3(2.6f * pull - 1.4f * push, 0f, 15f * reach) * hip;
            _moveNow = new Vector3(-0.018f * reach, 0.012f * reach, -0.018f * pull + 0.008f * push) * hip;
        }

        // ------------------------------------------------------------------ seen from outside
        /// <summary>The hands are at work on a part of the gun (or on their way back): this is not how the gun is held.</summary>
        internal bool Working => _weight > 0f;

        /// <summary>Where a hand of a soldier seen from outside has to be now (the middle of the fist, in the world) and how much
        /// (0: where the clips have it). In the owner's own view the script values above do it.</summary>
        internal bool HandAt(out Vector3 at, out float share, out bool left)
        {
            at = default; share = 0f; left = _kind == RosterGun.Revolver;
            if (_parts.moving == null || _gun == null || _gun.Owner == null || _gun.Owner.IsViewedFirstPerson || _gun.ReloadWritten) return false;
            var frame = _parts.moving.parent;
            if (_kind == RosterGun.BoltRifle)
            {
                float t = Time.time - Mathf.Max(_seen, _gun.ShotSeenAt);
                if (t > 1.33f || _gun.IsReloading) return false;
                share = Ease(t, 0.14f, 0.30f) - Ease(t, 1.15f, 1.33f);
                BoltAt(t, out float up, out float back);
                at = frame.TransformPoint(_rest + new Vector3(0f, 0f, -_travel * back) + Quaternion.Euler(0f, 0f, 55f * up) * _knob);
                return share > 0.001f;
            }
            if (_kind != RosterGun.Revolver || !_gun.IsReloading) return false;
            float s = _gun.ReloadDisplayProgress;
            // it pushes the cylinder out; fetches the loader (the clip's way to the belt and back); sets it and shuts the cylinder
            share = Ease(s, 0.06f, 0.16f) - Ease(s, 0.28f, 0.38f) + Ease(s, 0.46f, 0.58f) - Ease(s, 0.90f, 1f);
            // the second time it comes from below: the pistol clip's hand would reach over the gun for a slide that is not there
            float below = Ease(s, 0.38f, 0.46f);
            at = frame.TransformPoint(_rest + new Vector3(-0.036f * _open - 0.016f - 0.012f * below, -0.016f * _open - 0.004f - 0.030f * below, -0.034f));
            return share > 0.001f;
        }

        private void RevolverFromOutside(float u)
        {
            if (_parts.moving == null) return;
            _open = Ease(u, 0.12f, 0.20f) - Ease(u, 0.76f, 0.83f);
            _parts.moving.localPosition = _rest + new Vector3(-0.036f * _open, -0.016f * _open, 0f);
            if (u > 0.23f && u < 0.5f && !_dropped) { _dropped = true; DropCases(); }
            if (u < 0.05f) _dropped = false;
            if (_parts.rounds != null) Show(_parts.rounds, u < 0.23f || u > 0.62f);
            ShowLoader(u > 0.36f && u < 0.72f, u > 0.36f && u < 0.64f);
            _leftNow = _rightNow = _turnNow = _moveNow = Vector3.zero;
        }

        /// <summary>Called after the hands are drawn: the loader is where the left fist is, and goes onto the cylinder with it.</summary>
        internal void HoldLoader(Vector3 fist)
        {
            if (_loader == null || !_loaderShown) return;
            float u = _gun.ReloadDisplayProgress;
            var frame = _parts.moving.parent;
            Vector3 home = _parts.moving.position - frame.forward * (0.034f - 0.016f * Ease(u, 0.60f, 0.66f));
            _loader.SetPositionAndRotation(Vector3.Lerp(fist, home, Ease(u, 0.52f, 0.62f)), _parts.moving.rotation);
        }

        // ------------------------------------------------------------------ TALON .44
        private static readonly float[] s_loadPitch = { 0f, 0f, 0.14f, 10f, 0.21f, 52f, 0.30f, 52f, 0.42f, -18f, 0.68f, -18f, 0.78f, 2f, 0.86f, 5f, 1f, 0f },
                                        s_loadRoll = { 0f, 0f, 0.09f, -28f, 0.30f, -16f, 0.44f, -34f, 0.70f, -34f, 0.76f, 14f, 0.82f, -6f, 0.92f, 0f, 1f, 0f };

        private void RevolverReload(float u)
        {
            if (_parts.moving == null) return;
            float open = Ease(u, 0.06f, 0.14f) - Ease(u, 0.74f, 0.80f);
            Vector3 crane = new Vector3(-0.004f, 0.018f, _rest.z);
            _parts.moving.localPosition = crane + Quaternion.Euler(0f, 0f, 82f * open) * (_rest - crane);

            float pitch = Key(u, s_loadPitch), roll = Key(u, s_loadRoll);
            float held = Ease(u, 0f, 0.10f) - Ease(u, 0.84f, 1f);
            _turnNow = new Vector3(pitch, 0f, roll);
            _moveNow = new Vector3(-0.075f, 0.030f, -0.015f) * held;

            if (u > 0.21f && u < 0.5f && !_dropped) { _dropped = true; DropCases(); }
            if (u < 0.05f) _dropped = false;
            if (_parts.rounds != null) Show(_parts.rounds, u < 0.215f || u > 0.625f);

            Vector3 chambers = _parts.moving.localPosition;
            Vector3 seat = new Vector3(chambers.x, chambers.y, -0.0125f);
            Vector3 pouch = new Vector3(-0.17f, -0.20f, -0.10f), behind = seat + new Vector3(-0.012f, -0.006f, -0.062f);
            Vector3 loader = u < 0.46f ? pouch
                : u < 0.575f ? Vector3.Lerp(pouch, behind, Ease(u, 0.46f, 0.575f))
                : u < 0.655f ? Vector3.Lerp(behind, seat, Ease(u, 0.575f, 0.625f))
                : Vector3.Lerp(seat, seat + new Vector3(-0.055f, -0.16f, -0.05f), Ease(u, 0.655f, 0.72f));
            _loader.localPosition = loader;
            // the six rounds stay in the chambers once the loader has let go of them
            ShowLoader(u > 0.44f && u < 0.72f, u > 0.44f && u < 0.64f);

            Vector3 grip = _restKnown ? _leftRest : new Vector3(-0.03f, -0.05f, -0.15f);
            Vector3 atLoader = loader + new Vector3(-0.052f, -0.034f, -0.045f);
            Vector3 hand;
            if (u < 0.14f) hand = Vector3.Lerp(grip, chambers + new Vector3(-0.050f, -0.040f, -0.035f), Ease(u, 0.02f, 0.10f));
            else if (u < 0.46f) hand = Vector3.Lerp(chambers + new Vector3(-0.050f, -0.040f, -0.035f), pouch + new Vector3(-0.052f, -0.034f, -0.045f), Ease(u, 0.16f, 0.36f));
            else if (u < 0.66f) hand = atLoader;
            else if (u < 0.74f) hand = Vector3.Lerp(atLoader, chambers + new Vector3(-0.052f, -0.022f, -0.020f), Ease(u, 0.66f, 0.73f));
            else if (u < 0.81f) hand = chambers + new Vector3(-0.052f, -0.022f, -0.020f);       // snaps it shut
            else hand = Vector3.Lerp(chambers + new Vector3(-0.052f, -0.022f, -0.020f), grip, Ease(u, 0.81f, 0.94f));
            _leftNow = _restKnown ? hand - grip : Vector3.zero;
            _rightNow = Vector3.zero;
        }

        /// <summary>The written reload moves cylinder, rod and loader; here the cases fall and a loader that is given up in the hand drops.</summary>
        private void RevolverWritten()
        {
            bool running = _gun.ReloadVariation >= 0;
            float u = _gun.ReloadDisplayProgress;
            if (!running)
            {
                // (the parts are drawn full size again while they go home: ask what the reload last had, or a loader still in the pouch flies past the eye)
                if (_loaderShown && _loaderHeld) DropLoader();
                _loaderHeld = false;
                ShowLoader(false, false);
                return;
            }
            ShowLoader(u > 0.02f, u > 0.02f);
            _loaderHeld = _loader != null && _loader.localScale.x > 0.5f;
            if (u < 0.05f) _dropped = false;
            else if (!_dropped && _gun.ReloadProgress >= _gun.ReloadMagOutAt) { _dropped = true; DropCases(); }
        }

        private void ShowLoader(bool drum, bool tips)
        {
            if (_loader == null) return;
            _loaderShown = drum;
            Show(_loaderDrum, drum);
            Show(_loaderTips, tips);
        }

        private void DropLoader()
        {
            LR2RosterMeshes.Loader(out var body, out var rounds);
            var go = Fallen("RosterLoader", body);
            var tips = new GameObject("Rounds") { layer = go.layer };
            tips.transform.SetParent(go.transform, false);
            tips.AddComponent<MeshFilter>().sharedMesh = rounds.mesh;
            tips.AddComponent<MeshRenderer>().sharedMaterials = rounds.materials;
            // let go of with the speed the soldier has and thrown down: without them a sprint carried the eye into it
            Vector3 carried = _gun.Owner != null && _gun.Owner.Movement != null ? _gun.Owner.Movement.Velocity : Vector3.zero;
            go.AddComponent<FallingCase>().Launch(_loader, new Pose(Vector3.zero, Quaternion.identity), carried + Vector3.down * 2f, Random.insideUnitSphere * 200f, 0.02f);
        }

        private GameObject Fallen(string called, LR2RosterMeshes.Piece piece)
        {
            var go = new GameObject(called) { layer = _parts.moving.gameObject.layer };
            go.transform.SetPositionAndRotation(_parts.moving.position, _parts.moving.rotation);
            go.AddComponent<MeshFilter>().sharedMesh = piece.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = piece.materials;
            return go;
        }

        private void DropCases()
        {
            var mesh = LR2RosterMeshes.CaseMesh(out var materials);
            var piece = new LR2RosterMeshes.Piece { mesh = mesh, materials = materials };
            Vector3 carried = _gun.Owner != null && _gun.Owner.Movement != null ? _gun.Owner.Movement.Velocity : Vector3.zero;
            for (int i = 0; i < 6; i++)
            {
                float b = i * 60f * Mathf.Deg2Rad;
                // out of the chambers along them, and apart like a fan
                Vector3 out_ = new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0f);
                Vector3 v = carried + transform.rotation * (Vector3.back * Random.Range(0.12f, 0.4f) + out_ * Random.Range(0.05f, 0.2f));
                Fallen("RosterCase", piece).AddComponent<FallingCase>().Launch(_parts.moving, new Pose(out_ * 0.0133f + Vector3.back * 0.018f, Quaternion.identity), v, Random.insideUnitSphere * 700f, 0.006f);
            }
        }

        /// <summary>A case on its way down: it starts where the gun is drawn in this frame, strikes the ground, hops and lies there for a while.</summary>
        [DefaultExecutionOrder(600)]        // after the drawn body (550)
        private sealed class FallingCase : MonoBehaviour
        {
            private Transform _from;
            private Pose _place;
            private Vector3 _v, _spin;
            private float _age, _ground, _half;
            private bool _lies;

            public void Launch(Transform from, Pose place, Vector3 velocity, Vector3 spin, float half) { _from = from; _place = place; _v = velocity; _spin = spin; _half = half; }

            private void LateUpdate()
            {
                if (_from != null)
                {
                    transform.SetPositionAndRotation(_from.TransformPoint(_place.position), _from.rotation * _place.rotation);
                    _from = null;
                    _ground = Physics.Raycast(transform.position, Vector3.down, out var hit, 4f, LR2.Core.LR2Layers.GroundMask, QueryTriggerInteraction.Ignore) ? hit.point.y + _half : -1e6f;
                    return;
                }
                _age += Time.deltaTime;
                if (_age > (_lies ? 7f : 3f)) { Destroy(gameObject); return; }
                if (_lies) return;
                _v += Physics.gravity * Time.deltaTime;
                Vector3 at = transform.position + _v * Time.deltaTime;
                transform.Rotate(_spin * Time.deltaTime, Space.World);
                if (at.y < _ground)
                {
                    at.y = _ground;
                    if (_v.y > -0.6f)
                    {
                        _lies = true;
                        Vector3 along = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                        transform.rotation = Quaternion.LookRotation(along.sqrMagnitude > 0.01f ? along : Vector3.forward);
                    }
                    else { _v = new Vector3(_v.x * 0.5f, -_v.y * 0.3f, _v.z * 0.5f); _spin *= -0.6f; }
                }
                transform.position = at;
            }
        }

        private Transform Piece(Transform parent, string called, LR2RosterMeshes.Piece piece)
        {
            var go = new GameObject(called) { layer = _parts.moving.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = piece.mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = piece.materials;
            return go.transform;
        }

        /// <summary>Its bone rests where it sits with the rounds in the closed cylinder; only the two meshes under it are switched on and off.</summary>
        private void MakeLoader()
        {
            LR2RosterMeshes.Loader(out var body, out var rounds);
            _loader = new GameObject("SpeedLoader") { layer = _parts.moving.gameObject.layer }.transform;
            _loader.SetParent(_parts.moving.parent, false);
            _loader.localPosition = new Vector3(_rest.x, _rest.y, _rest.z - 0.0125f);
            _loaderDrum = Piece(_loader, "LoaderDrum", body);
            var tips = new GameObject("LoaderRounds") { layer = _loader.gameObject.layer }.transform;
            tips.SetParent(_loader, false);
            _loaderTips = Piece(tips, "LoaderTips", rounds);
            ShowLoader(false, false);
        }

        /// <summary>The rod that pushes the cases out, with its star: it hides in the barrel's lug while the cylinder is shut.</summary>
        private void MakeEjector()
        {
            _ejector = Piece(_parts.moving, "Ejector", LR2RosterMeshes.Ejector());
        }

        // ------------------------------------------------------------------ BULWARK G-80
        private void BeltReload(float u)
        {
            float open = Ease(u, 0.09f, 0.18f) - Ease(u, 0.775f, 0.835f);
            Quaternion lid = Quaternion.Euler(27f * open, 0f, 0f);
            TurnCover(lid);

            // the box: pulled down and away to the left, a full one brought up from there
            Vector3 away = new Vector3(-0.22f, -0.13f, -0.06f), tug = new Vector3(-0.095f, -0.030f, 0f);     // out to the left, where it is seen
            Vector3 box = u < 0.25f ? Vector3.zero
                : u < 0.31f ? tug * Ease(u, 0.25f, 0.31f)
                : u < 0.47f ? Vector3.Lerp(tug, away, Ease(u, 0.31f, 0.42f))
                : u < 0.60f ? Vector3.Lerp(away, tug, Ease(u, 0.47f, 0.60f))
                : tug * (1f - Ease(u, 0.60f, 0.645f));
            if (_parts.magazine != null)
            {
                var bone = _parts.magazine.parent;
                _parts.magazine.localPosition = _magRest + bone.InverseTransformVector(transform.TransformVector(box));
                Show(_parts.magazine, u < 0.42f || u > 0.47f);
            }
            if (_parts.belt != null) Show(_parts.belt, u < 0.28f || u > 0.69f);

            // the left hand: latch, cover, box, belt, cover again
            Vector3 grip = _restKnown ? _leftRest : new Vector3(-0.05f, -0.06f, 0.15f);
            Vector3 latch = CoverHinge + lid * (new Vector3(-0.024f, 0.036f, -0.120f) - CoverHinge) + new Vector3(-0.070f, -0.040f, -0.010f);
            Vector3 handle = new Vector3(-0.100f, -0.100f, 0.000f);
            Vector3 tray = new Vector3(-0.070f, 0.030f, -0.030f);
            Vector3 hand;
            if (u < 0.09f) hand = Vector3.Lerp(grip, latch, Ease(u, 0.01f, 0.09f));
            else if (u < 0.18f) hand = latch;
            else if (u < 0.25f) hand = Vector3.Lerp(latch, handle, Ease(u, 0.18f, 0.25f));
            else if (u < 0.645f) hand = handle + box;
            else if (u < 0.71f) hand = Vector3.Lerp(handle, tray + new Vector3(0f, 0f, 0.035f), Ease(u, 0.645f, 0.69f));
            else if (u < 0.75f) hand = tray + new Vector3(0f, 0f, 0.035f * (1f - Ease(u, 0.71f, 0.75f)));
            else if (u < 0.775f) hand = Vector3.Lerp(tray, latch, Ease(u, 0.75f, 0.775f));
            else if (u < 0.86f) hand = latch;
            else hand = Vector3.Lerp(latch, grip, Ease(u, 0.86f, 0.98f));
            _leftNow = _restKnown ? hand - grip : Vector3.zero;
            _rightNow = Vector3.zero;

            float held = Ease(u, 0f, 0.10f) - Ease(u, 0.86f, 1f);
            float slap = Ease(u, 0.80f, 0.835f) - Ease(u, 0.835f, 0.89f), seat = Ease(u, 0.60f, 0.645f) - Ease(u, 0.645f, 0.70f);
            _turnNow = new Vector3(9f * held - 3.5f * slap + 2f * seat, 0f, -34f * held);
            float boxing = Ease(u, 0.20f, 0.30f) - Ease(u, 0.64f, 0.72f);      // the gun comes up so that the box is seen changing
            _moveNow = new Vector3(-0.085f, 0.070f, 0.030f) * held + new Vector3(-0.010f, 0.065f, 0.070f) * boxing
                + new Vector3(0f, -0.012f * slap + 0.008f * seat, 0f);
        }

        /// <summary>The feed cover lifts on its front hinge and the sight on it goes up with it.</summary>
        private void TurnCover(Quaternion lid)
        {
            if (_parts.cover == null) return;
            if (_sights == null)
            {
                var found = GetComponentsInChildren<ScopeAttachment>(true);
                _sights = new Transform[found.Length];
                _sightPos = new Vector3[found.Length];
                _sightRot = new Quaternion[found.Length];
                for (int i = 0; i < found.Length; i++)
                {
                    _sights[i] = found[i].transform;
                    _sightPos[i] = _sights[i].localPosition;
                    _sightRot[i] = _sights[i].localRotation;
                }
            }
            _parts.cover.localRotation = lid;
            _parts.cover.localPosition = CoverHinge - lid * CoverHinge;
            Vector3 hinge = transform.TransformPoint(CoverHinge);
            Quaternion world = transform.rotation * lid * Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < _sights.Length; i++)
            {
                var s = _sights[i];
                if (s == null) continue;
                s.localPosition = _sightPos[i];
                s.localRotation = _sightRot[i];
                s.SetPositionAndRotation(hinge + world * (s.position - hinge), world * s.rotation);
            }
        }

        private void RestoreReload()
        {
            if (_kind == RosterGun.Revolver)
            {
                if (_parts.moving != null) _parts.moving.localPosition = _rest;
                if (_parts.rounds != null) Show(_parts.rounds, true);
                ShowLoader(false, false);
                _dropped = false;
                _open = 0f;
            }
            else if (_kind == RosterGun.Lmg)
            {
                if (_parts.magazine != null) { _parts.magazine.localPosition = _magRest; Show(_parts.magazine, true); }
                if (_parts.belt != null) Show(_parts.belt, true);
                TurnCover(Quaternion.identity);
            }
        }

        private static void Show(Transform t, bool on)
        {
            if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
        }

        /// <summary>Values at times, eased from one to the next: t0, v0, t1, v1, ...</summary>
        private static float Key(float t, float[] tv)
        {
            if (t <= tv[0]) return tv[1];
            for (int i = 2; i + 1 < tv.Length; i += 2)
                if (t <= tv[i]) return Mathf.Lerp(tv[i - 1], tv[i + 1], Ease(t, tv[i - 2], tv[i]));
            return tv[tv.Length - 1];
        }

        private static float Ease(float t, float from, float to) => Mathf.SmoothStep(0f, 1f, (t - from) / (to - from));
    }
}
