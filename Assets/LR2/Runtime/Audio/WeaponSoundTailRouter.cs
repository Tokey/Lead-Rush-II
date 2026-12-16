using UnityEngine;

namespace LR2.Audio
{
    /// <summary>Shared, allocation-free policy for selecting and limiting environmental weapon tails.</summary>
    public sealed class WeaponSoundTailRouter : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] private float indoorGain = 1f;
        [SerializeField, Range(0f, 1f)] private float outdoorGain = 0.65f;
        [SerializeField, Min(1)] private int maxOverlappingTails = 4;
        [SerializeField, Min(0.01f)] private float minimumTailGap = 0.045f;
        private float _lastTailTime = -999f;
        private float _lastOwnTailTime = -999f;
        private int _activeTails;

        public int ActiveTailCount => _activeTails;
        public float Gain(bool indoors) => indoors ? indoorGain : outdoorGain;
        public bool IsFull => _activeTails >= maxOverlappingTails;

        /// <summary>
        /// Takes a place for one echo. B240: the gap is measured both ways, so an echo that was booked for later (a far shot,
        /// on its way at the speed of sound) does not shut out one that plays now, and the listener's own gun only keeps the
        /// gap to its own last shot.
        /// </summary>
        public bool CanPlay(float now, bool ownGun = false)
        {
            if (IsFull || Mathf.Abs(now - (ownGun ? _lastOwnTailTime : _lastTailTime)) < minimumTailGap) return false;
            _lastTailTime = now;
            if (ownGun) _lastOwnTailTime = now;
            _activeTails++;
            return true;
        }

        public void CancelReservation() => NotifyTailEnded();

        public void NotifyTailEnded()
        {
            if (_activeTails > 0) _activeTails--;
        }
    }
}
