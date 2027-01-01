using LR2.Audio;
using UnityEngine;

namespace LR2.FX
{
    [RequireComponent(typeof(Rigidbody))]
    public class ShellCasing : MonoBehaviour
    {
        public SoundSet impactSound;
        private int _bounceCount;
        private float _lastBounceTime;
        private bool _touched;
        private Rigidbody _rb;

        public Rigidbody Body => _rb != null ? _rb : (_rb = GetComponent<Rigidbody>());

        private void OnEnable()
        {
            _bounceCount = 0;
            _lastBounceTime = -10f;
            _touched = false;
        }

        // back to the pool: the case itself may stay where it lies (B290). One that never touched anything flew on into nothing.
        private void OnDisable()
        {
            // 29: a case set down too softly to clink stays on the floor too
            if (_bounceCount > 0) LR2FloorBrass.Leave(transform);
            else if (_touched && LR2.Core.LR2Tweaks.On("SoftCasings")) { LR2FloorBrass.Leave(transform); LR2.Core.LR2Tweaks.Log("SoftCasings"); }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision == null) return;
            _touched = true;
            LR2GunAudio.PlayShellCasingBounce(
                transform.position, collision.collider, impactSound,
                collision.relativeVelocity.magnitude, ref _bounceCount, ref _lastBounceTime);
        }
    }
}
