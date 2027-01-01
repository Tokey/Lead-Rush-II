using LR2.Audio;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.Weapons.Roster
{
    /// <summary>
    /// The moving part of a roster gun, driven by its shots: the shotgun's and the machine gun's charging handle slam back, the
    /// bolt rifle's bolt is drawn and closed by hand between rounds, the revolver's cylinder turns one chamber. In the revolver's reload
    /// the cylinder swings out, the cases fall, a loader brings six new rounds and the hand shuts it. Only what is drawn: where the hands
    /// have to be for it is told by <see cref="HandAt"/>, and LR2BodyLife takes the drawn hands there.
    /// </summary>
    public sealed class LR2RosterMotion : MonoBehaviour
    {
        private LR2Firearm _gun;
        private RosterGun _kind;
        private Transform _part, _loader;
        private Vector3 _rest, _knob;
        private float _travel, _seen, _turn, _turnTo, _open;
        private bool _sounded, _emptied;

        public void Initialize(LR2Firearm gun, RosterGun kind, Transform part, LR2RosterMeshes.Model model)
        {
            _gun = gun;
            _kind = kind;
            _part = part;
            _travel = model.travel;
            if (part != null) _rest = part.localPosition;
            _seen = gun.ShotSeenAt;
            if (part == null) return;
            if (kind == RosterGun.BoltRifle) _knob = Knob(part.GetComponent<MeshFilter>().sharedMesh);
            if (kind == RosterGun.Revolver)
            {
                _loader = LR2RosterMeshes.Loader(part.parent, part.gameObject.layer);
                _loader.gameObject.SetActive(false);
            }
        }

        /// <summary>The end of the bolt's handle: what stands farthest from the axis of the bolt.</summary>
        private static Vector3 Knob(Mesh mesh)
        {
            if (!mesh.isReadable) return new Vector3(mesh.bounds.max.x, mesh.bounds.min.y, mesh.bounds.center.z);
            var v = mesh.vertices;
            float far = 0f;
            foreach (var p in v) far = Mathf.Max(far, new Vector2(p.x, p.y).sqrMagnitude);
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var p in v) if (new Vector2(p.x, p.y).sqrMagnitude > far * 0.72f) { sum += p; n++; }
            return sum / Mathf.Max(1, n);
        }

        private void OnDisable()
        {
            if (_part != null && _kind != RosterGun.Revolver) _part.localPosition = _rest;
            if (_part != null && _kind == RosterGun.BoltRifle) _part.localRotation = Quaternion.identity;
            _open = 0f;
            _emptied = false;
            if (_part != null && _kind == RosterGun.Revolver) _part.localPosition = _rest;
            if (_loader != null) _loader.gameObject.SetActive(false);
        }

        // up, back, forward, down: from 0.26 s to 0.99 s of the 1.43 s between rounds; the hand is back on the grip at 1.15 s
        private static void BoltAt(float t, out float up, out float back)
        {
            up = Ease(t, 0.26f, 0.38f) - Ease(t, 0.88f, 0.99f);
            back = Ease(t, 0.38f, 0.56f) - Ease(t, 0.68f, 0.87f);
        }

        /// <summary>Where a hand has to be now (the middle of the fist, in the world) and how much (0: where the clips have it).</summary>
        internal bool HandAt(out Vector3 at, out float share, out bool left)
        {
            at = default; share = 0f; left = _kind == RosterGun.Revolver;
            if (_part == null || _gun == null) return false;
            if (_kind == RosterGun.BoltRifle)
            {
                float t = Time.time - Mathf.Max(_seen, _gun.ShotSeenAt);
                if (t > 1.15f || _gun.IsReloading) return false;
                share = Ease(t, 0.10f, 0.26f) - Ease(t, 0.97f, 1.15f);
                BoltAt(t, out float up, out float back);
                at = _part.parent.TransformPoint(_rest + new Vector3(0f, 0f, -_travel * back) + Quaternion.Euler(0f, 0f, 55f * up) * _knob + new Vector3(0.006f, -0.034f, 0.01f) * back);     // drawn back the fist is under the knob, not before the lens of the scope
                return share > 0.001f;
            }
            if (_kind != RosterGun.Revolver || !_gun.IsReloading) return false;
            float s = _gun.ReloadDisplayProgress;
            // it pushes the cylinder out; fetches the loader (the clip's way to the belt and back); sets it and shuts the cylinder
            share = Ease(s, 0.06f, 0.16f) - Ease(s, 0.28f, 0.38f) + Ease(s, 0.46f, 0.58f) - Ease(s, 0.90f, 1f);
            // the second time it comes from below: the pistol clip's hand would reach over the gun for a slide that is not there
            float below = Ease(s, 0.38f, 0.46f);
            at = _part.parent.TransformPoint(_rest + new Vector3(-0.036f * _open - 0.016f - 0.012f * below, -0.016f * _open - 0.004f - 0.030f * below, -0.034f));
            return share > 0.001f;
        }

        private void LateUpdate()
        {
            if (_part == null || _gun == null) return;
            float at = _gun.ShotSeenAt;
            if (at > _seen + 0.001f)
            {
                _seen = at;
                _sounded = false;
                _turnTo += 60f;
            }
            float t = Time.time - _seen;
            switch (_kind)
            {
                case RosterGun.Revolver:
                    _turn = Mathf.MoveTowards(_turn, _turnTo, Time.deltaTime * 700f);
                    SwingOut();
                    _part.localRotation = Quaternion.Euler(0f, 0f, _turn + 25f * _open);
                    _part.localPosition = _rest + new Vector3(-0.036f * _open, -0.016f * _open, 0f);
                    break;
                case RosterGun.BoltRifle:
                {
                    BoltAt(t, out float up, out float back);
                    _part.localRotation = Quaternion.Euler(0f, 0f, 55f * up);
                    _part.localPosition = _rest + new Vector3(0f, 0f, -_travel * back);
                    if (!_sounded && t > 0.32f && t < 0.6f)
                    {
                        _sounded = true;
                        var a = _gun.Definition != null ? _gun.Definition.audio : null;
                        var owner = _gun.Owner;
                        if (a != null && a.boltCharge != null && a.boltCharge.IsValid)
                            LR2Audio.PlayAt(a.boltCharge, _part.position, owner != null && owner.IsHeardFirstPerson ? 0.85f : 0.5f);
                    }
                    break;
                }
                default:
                {
                    float back = t < 0.025f ? t / 0.025f : 1f - Mathf.Clamp01((t - 0.025f) / 0.055f);
                    _part.localPosition = _rest + new Vector3(0f, 0f, -_travel * Mathf.Clamp01(back));
                    break;
                }
            }
        }

        private void SwingOut()
        {
            bool loads = _gun.IsReloading;
            float s = loads ? _gun.ReloadDisplayProgress : 1f;
            if (loads) _open = Ease(s, 0.12f, 0.20f) - Ease(s, 0.76f, 0.83f);
            else _open = Mathf.MoveTowards(_open, 0f, Time.deltaTime / 0.08f);
            if (loads && !_emptied && s > 0.23f && s < 0.5f)
            {
                _emptied = true;
                Vector3 carried = _gun.Owner != null && _gun.Owner.Movement != null ? _gun.Owner.Movement.Velocity : Vector3.zero;
                DropCases(carried);
            }
            if (!loads) _emptied = false;
            // the loader: in the fist from the belt to the cylinder, then dropped
            bool shown = loads && s > 0.36f && s < 0.72f;
            if (_loader == null) return;
            if (_loader.gameObject.activeSelf != shown) _loader.gameObject.SetActive(shown);
        }

        /// <summary>Six cases slide out of the back of the cylinder and fall.</summary>
        private void DropCases(Vector3 carried)
        {
            if (Case == null) return;
            for (int i = 0; i < 6; i++)
            {
                float b = (i * 60f) * Mathf.Deg2Rad, odd = ((i * 7) % 5) / 5f;
                Vector3 from = _part.TransformPoint(new Vector3(Mathf.Cos(b) * 0.0133f, Mathf.Sin(b) * 0.0133f, -0.020f - 0.004f * i));
                var go = LR2Pool.Spawn(Case, from, _part.rotation * Quaternion.Euler(0f, 90f, 0f), 4f);
                if (go == null) continue;
                if (LR2RealFx.Brass) LR2BrassLook.Dress(go);
                var rb = go.GetComponent<Rigidbody>();
                if (rb == null) continue;
                rb.linearVelocity = carried - _part.forward * (0.55f + 0.3f * odd) + Vector3.down * 0.5f + _part.right * (0.12f * (odd - 0.4f));
                rb.angularVelocity = new Vector3(odd * 9f - 4f, 3f - odd * 7f, 5f * odd);
            }
        }

        /// <summary>The fired case of the gun it was made from.</summary>
        internal GameObject Case { get; set; }

        /// <summary>Called after the hands are drawn: the loader is where the left fist is, and goes onto the cylinder with it.</summary>
        internal void HoldLoader(Vector3 fist, Quaternion gunTurn)
        {
            if (_loader == null || !_loader.gameObject.activeSelf) return;
            float on = Ease(_gun.ReloadDisplayProgress, 0.52f, 0.62f);
            Vector3 home = _part.position - _part.parent.forward * (0.034f - 0.016f * Ease(_gun.ReloadDisplayProgress, 0.60f, 0.66f));
            _loader.SetPositionAndRotation(Vector3.Lerp(fist, home, on), _part.rotation);
        }

        private static float Ease(float t, float from, float to) => Mathf.SmoothStep(0f, 1f, (t - from) / (to - from));
    }
}
