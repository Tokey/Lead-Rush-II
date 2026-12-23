using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// B249 (user 12-15: "while firing the firing jack does not move. the gun need more anims"). The demo's fire clip for the
    /// guns is empty, so in LR2 nothing on a gun moved when it fired. This component moves the gun's own parts in code, on top
    /// of the pose of the gun's Animator:
    /// <list type="bullet">
    /// <item>the bolt (AK charging handle with its carrier, Mk18 bolt carrier, FAL handle, Mk23 slide) runs back and forward
    /// once per shot: open in 22 ms, closed again after about 70 ms, faster if the rate of fire asks for it;</item>
    /// <item>Mk18 and Mk23 stay open after the last round, as their reload clips start with the bolt locked back;</item>
    /// <item>the magazine shakes by a millimetre with each shot;</item>
    /// <item>the AK safety lever turns when the fire mode changes.</item>
    /// </list>
    /// During a reload the reload clip owns all parts. Works for bots and for the killcam replay too. Off in scripted runs
    /// unless the new weapon effects are asked for, so the pinned bench picture stays as it was.
    /// </summary>
    [DefaultExecutionOrder(350)] // after the gun's Animator, before LR2GunFx
    [DisallowMultipleComponent]
    public sealed class LR2GunParts : MonoBehaviour
    {
        private struct Kind
        {
            public string bone;
            public float stroke;     // metres the part travels back
            public bool staysOpen;   // after the last round
        }

        // The reload clips move these parts by 149, 90, 109 and 55 mm. A part that stays open has to stop where its reload
        // clip starts, so those two use the full way.
        private static readonly Kind[] Kinds =
        {
            new Kind { bone = "Charge", stroke = 0.122f },
            new Kind { bone = "Bolt", stroke = 0.090f, staysOpen = true },
            new Kind { bone = "ChargingHandle", stroke = 0.088f },
            new Kind { bone = "Slider", stroke = 0.055f, staysOpen = true },
        };

        private const float OpenSeconds = 0.022f, DwellSeconds = 0.004f, CloseSeconds = 0.046f;
        private const float FirstFrameLead = 0.004f;        // the part already moves in the frame that shows the flash
        private const float MagazineShake = 0.0013f, MagazineShakeHz = 27f, MagazineShakeDecay = 26f;
        private const float SelectorDegrees = 17f, SelectorSeconds = 0.09f;

        private LR2Firearm _gun;
        private Transform _bolt, _magazine, _selector;
        private Vector3 _boltRest, _boltBack, _magazineRest, _magazineShake;
        private Quaternion _selectorRest;
        private Vector3 _selectorAxis;
        private bool _staysOpen;
        private float _shotAt = -10f;
        private float _selectorAngle;
        // B265: every round moves the parts a little differently
        private readonly System.Random _rng = new System.Random();
        private float _open = 1f, _close = 1f, _stroke = 1f, _bounce, _shakeHz = MagazineShakeHz;
        private Vector3 _shakeSide, _magazineShakeNow;
        private bool _moved;

        /// <summary>Metres the bolt is back from its closed place in this frame (checks).</summary>
        public float BoltTravel { get; private set; }
        /// <summary>Most the bolt was back, and how many times it opened, since <see cref="ResetMeasure"/>.</summary>
        public float MaxBoltTravel { get; private set; }
        public int BoltCycles { get; private set; }
        public string BoltName => _bolt != null ? _bolt.name : "none";
        public Transform Bolt => _bolt;
        public Transform Magazine => _magazine;
        public void ResetMeasure() { MaxBoltTravel = 0f; BoltCycles = 0; }

        public static bool Allowed => !LR2RunFlags.IsAutomatedRun || LR2WeaponFxSettings.Enabled;

        /// <summary>Finds the parts of a gun whose Animator stands in its base pose. Called each time the gun is drawn.</summary>
        public static LR2GunParts Attach(LR2Firearm gun)
        {
            if (gun == null || !Allowed) return null;
            var parts = gun.GetComponent<LR2GunParts>();
            if (parts == null) parts = gun.gameObject.AddComponent<LR2GunParts>();
            if (parts != null) parts.Bind(gun);
            return parts;
        }

        private void Bind(LR2Firearm gun)
        {
            _gun = gun;
            _bolt = _magazine = _selector = null;
            _shotAt = -10f;
            _moved = false;
            BoltTravel = 0f;
            foreach (var smr in gun.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                foreach (var bone in smr.bones)
                {
                    if (bone == null) continue;
                    if (_magazine == null && bone.name == "Mag") _magazine = bone;
                    if (_selector == null && bone.name == "Safety") _selector = bone;
                    if (_bolt != null) continue;
                    for (int k = 0; k < Kinds.Length; k++)
                        if (bone.name == Kinds[k].bone)
                        {
                            _bolt = bone;
                            _staysOpen = Kinds[k].staysOpen;
                            _boltRest = bone.localPosition;
                            // one metre along the bore to the rear, in the units of the bone's parent
                            _boltBack = bone.parent.InverseTransformVector(-gun.Muzzle.forward) * Kinds[k].stroke;
                            break;
                        }
                }
                if (_bolt != null) break;
            }
            if (_magazine != null)
            {
                _magazineRest = _magazine.localPosition;
                _magazineShake = _magazine.parent.InverseTransformVector(gun.Muzzle.up * -0.8f - gun.Muzzle.forward * 0.6f) * MagazineShake;
                _shakeSide = _magazine.parent.InverseTransformVector(gun.Muzzle.right) * MagazineShake;
                _magazineShakeNow = _magazineShake;
            }
            if (_selector != null)
            {
                _selectorRest = _selector.localRotation;
                _selectorAxis = _selector.parent.InverseTransformDirection(gun.Muzzle.right).normalized;
                _selectorAngle = SelectorTarget;
            }
        }

        private float SelectorTarget => _gun != null && _gun.FireMode == FireMode.Semi && _gun.CanFireAuto ? SelectorDegrees : 0f;

        /// <summary>A round was fired (live, by a bot, or in the killcam replay).</summary>
        public void OnShot()
        {
            _shotAt = Time.time;
            BoltCycles++;
            if (!LR2ShotVariety.Enabled) return;
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)_rng.NextDouble());
            _open = Range(0.90f, 1.12f);
            _close = Range(0.90f, 1.16f);
            _stroke = Range(0.965f, 1f);
            _bounce = Range(0f, 0.045f);
            _shakeHz = MagazineShakeHz * Range(0.80f, 1.22f);
            _magazineShakeNow = _magazineShake * Range(0.55f, 1.45f) + _shakeSide * Range(-0.7f, 0.7f);
        }

        /// <summary>Puts every part back where the Animator has it: before a reload, when the gun is put away or dropped.</summary>
        public void Release()
        {
            _shotAt = -10f;
            BoltTravel = 0f;
            if (!_moved) return;
            _moved = false;
            if (_bolt != null) _bolt.localPosition = _boltRest;
            if (_magazine != null) _magazine.localPosition = _magazineRest;
            if (_selector != null) _selector.localRotation = _selectorRest;
        }

        private void OnDisable() => Release();

        private void LateUpdate()
        {
            if (_gun == null || _gun.IsReloading) { BoltTravel = 0f; return; }
            float since = Time.time - _shotAt;
            bool open = _staysOpen && _gun.AmmoInMagazine <= 0;
            float selector = _selector != null ? SelectorTarget : 0f;
            if (since > 0.3f && !open && Mathf.Approximately(selector, 0f) && Mathf.Approximately(_selectorAngle, 0f))
            {
                if (_moved) Release();
                return;
            }
            _moved = true;

            if (_bolt != null)
            {
                float back = BoltPhase(since, open);
                _bolt.localPosition = _boltRest + _boltBack * back;
                BoltTravel = back * _boltBack.magnitude * _bolt.parent.lossyScale.x;
                if (BoltTravel > MaxBoltTravel) MaxBoltTravel = BoltTravel;
            }
            if (_magazine != null && !_gun.MagazineMoving)
            {
                float shake = since < 0.3f ? Mathf.Exp(-MagazineShakeDecay * since) * Mathf.Sin(2f * Mathf.PI * _shakeHz * (since + FirstFrameLead)) : 0f;
                _magazine.localPosition = _magazineRest + _magazineShakeNow * shake;
            }
            if (_selector != null)
            {
                _selectorAngle = Mathf.MoveTowards(_selectorAngle, selector, SelectorDegrees / SelectorSeconds * Time.deltaTime);
                _selector.localRotation = Quaternion.AngleAxis(_selectorAngle, _selectorAxis) * _selectorRest;
            }
        }

        /// <summary>0 = closed, 1 = fully back, at a time after the shot.</summary>
        private float BoltPhase(float since, bool open)
        {
            float t = since + FirstFrameLead, opens = OpenSeconds * _open, closes = CloseSeconds * _close;
            float way = open ? 1f : _stroke;                          // a part that stays open stops where the reload clip starts
            float cycle = opens + DwellSeconds + closes;
            float room = 0.92f * 60f / Mathf.Max(60f, _gun.Rpm);      // closed again before the next round
            if (room < cycle) t *= cycle / room;
            if (t < opens)
            {
                float u = 1f - t / opens;                             // thrown back, slowed by its spring
                return (1f - u * u) * way;
            }
            if (open) return 1f;                                      // held by the bolt catch
            t -= opens + DwellSeconds;
            if (t <= 0f) return way;
            if (t < closes) return (1f - Mathf.Pow(t / closes, 1.6f)) * way;   // pushed forward, faster and faster
            t = (t - closes) / 0.012f;
            return t < 1f ? _bounce * 4f * t * (1f - t) : 0f;         // and back a hair when it hits the front
        }
    }
}
