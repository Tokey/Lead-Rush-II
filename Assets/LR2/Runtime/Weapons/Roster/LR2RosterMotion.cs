using LR2.Audio;
using UnityEngine;

namespace LR2.Weapons.Roster
{
    /// <summary>
    /// The moving part of a roster gun, driven by its shots: the shotgun's and the machine gun's charging handle slam back, the
    /// bolt rifle's bolt is drawn and closed by hand between rounds, the revolver's cylinder turns one chamber.
    /// </summary>
    public sealed class LR2RosterMotion : MonoBehaviour
    {
        private LR2Firearm _gun;
        private RosterGun _kind;
        private Transform _part;
        private Vector3 _rest;
        private float _travel, _seen, _turn, _turnTo;
        private bool _sounded;

        public void Initialize(LR2Firearm gun, RosterGun kind, Transform part, LR2RosterMeshes.Model model)
        {
            _gun = gun;
            _kind = kind;
            _part = part;
            _travel = model.travel;
            if (part != null) _rest = part.localPosition;
            _seen = gun.ShotSeenAt;
        }

        private void OnDisable()
        {
            if (_part != null && _kind != RosterGun.Revolver) _part.localPosition = _rest;
            if (_part != null && _kind == RosterGun.BoltRifle) _part.localRotation = Quaternion.identity;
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
                    _part.localRotation = Quaternion.Euler(0f, 0f, _turn);
                    break;
                case RosterGun.BoltRifle:
                {
                    // up, back, forward, down: from 0.3 s to 1.15 s of the 1.43 s between rounds
                    float up = Ease(t, 0.30f, 0.42f) - Ease(t, 1.02f, 1.15f);
                    float back = Ease(t, 0.42f, 0.62f) - Ease(t, 0.80f, 1.02f);
                    _part.localRotation = Quaternion.Euler(0f, 0f, 55f * up);
                    _part.localPosition = _rest + new Vector3(0f, 0f, -_travel * back);
                    if (!_sounded && t > 0.36f && t < 0.6f)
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

        private static float Ease(float t, float from, float to) => Mathf.SmoothStep(0f, 1f, (t - from) / (to - from));
    }
}
