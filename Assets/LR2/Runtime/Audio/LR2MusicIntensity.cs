using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// B211: how hard the local player is playing right now, as one number from 0 to 1.
    /// Five leaky counters (own shots, hits taken, hits dealt, bullets passing close, other people's shots nearby)
    /// are turned into five heats and merged as a probabilistic OR, so spraying a magazine, taking two hits
    /// and killing someone all read as "a lot" without any hand-tuned sum. The result is followed with a fast attack
    /// and a slow release. Plain C#: no Unity objects, no allocation, easy to unit test.
    /// </summary>
    public sealed class LR2MusicIntensity
    {
        /// <summary>Rise speed in intensity per second. 3.0 takes 0 to 0.9 in 0.3 s.</summary>
        public float attackPerSecond = 3.0f;
        /// <summary>Fall speed in intensity per second. 0.09 takes 0.9 to 0.2 in about 8 s.</summary>
        public float releasePerSecond = 0.09f;
        /// <summary>A kill within this many seconds of the last one continues the streak.</summary>
        public float streakWindowSeconds = 12f;

        private float _fire, _taken, _dealt, _near, _nearby;

        /// <summary>Smoothed intensity 0..1 (the value the music follows).</summary>
        public float Value { get; private set; } = 0.04f;
        /// <summary>Unsmoothed intensity from events only, before floors and the attack and release.</summary>
        public float Heat { get; private set; }
        /// <summary>Seconds since the player shot, was hit, hit someone, or a bullet passed close.</summary>
        public float SecondsSinceContact { get; private set; } = 99f;
        public float SecondsSinceKill { get; private set; } = 99f;
        public int KillStreak { get; private set; }

        public void Reset()
        {
            _fire = _taken = _dealt = _near = _nearby = 0f;
            Heat = 0f;
            Value = 0.04f;
            SecondsSinceContact = 99f;
            SecondsSinceKill = 99f;
            KillStreak = 0;
        }

        public void PlayerShot()
        {
            _fire += 1f;
            SecondsSinceContact = 0f;
        }

        /// <param name="distance01">0 = beside the player, 1 = at the edge of hearing range.</param>
        public void NearbyShot(float distance01)
        {
            _nearby += Mathf.Lerp(1f, 0.25f, Mathf.Clamp01(distance01));
            if (distance01 < 0.4f) SecondsSinceContact = Mathf.Min(SecondsSinceContact, 1f);
        }

        public void HitTaken(float damage)
        {
            _taken += damage >= 28f ? 1.4f : 0.9f;
            SecondsSinceContact = 0f;
        }

        public void HitDealt(bool killed)
        {
            _dealt += killed ? 1.6f : 0.7f;
            SecondsSinceContact = 0f;
        }

        public void PlayerKill()
        {
            _dealt += 1.2f;
            SecondsSinceContact = 0f;
            KillStreak = SecondsSinceKill <= streakWindowSeconds ? KillStreak + 1 : 1;
            SecondsSinceKill = 0f;
        }

        public void PlayerDied()
        {
            _fire = _taken = _dealt = _near = _nearby = 0f;
            KillStreak = 0;
            Value = Mathf.Min(Value, 0.30f);
        }

        /// <param name="closeness">0 = at the edge of the near-miss radius, 1 = grazed the head.</param>
        public void NearMiss(float closeness)
        {
            _near += Mathf.Lerp(0.5f, 1.2f, Mathf.Clamp01(closeness));
            SecondsSinceContact = 0f;
        }

        public void Explosion()
        {
            _taken += 0.8f;
            SecondsSinceContact = Mathf.Min(SecondsSinceContact, 0.5f);
        }

        /// <summary>
        /// Advances the counters and the smoothed value.
        /// </summary>
        /// <param name="externalFloor">Floor from outside the event counters: match progress, enemy proximity, low health, tight score, time left.</param>
        /// <param name="cap">Ceiling for the value; the director keeps the early-match cap here.</param>
        public void Tick(float dt, bool sprinting, float externalFloor, float cap)
        {
            if (dt <= 0f) return;
            SecondsSinceContact += dt;
            SecondsSinceKill += dt;
            if (KillStreak > 0 && SecondsSinceKill > streakWindowSeconds) KillStreak = 0;

            _fire *= Mathf.Exp(-dt / 1.5f);
            _taken *= Mathf.Exp(-dt / 4.0f);
            _dealt *= Mathf.Exp(-dt / 4.0f);
            _near *= Mathf.Exp(-dt / 2.5f);
            _nearby *= Mathf.Exp(-dt / 2.5f);

            float hFire = 0.95f * (1f - Mathf.Exp(-_fire / 2.0f));
            float hTaken = 1.00f * (1f - Mathf.Exp(-_taken / 1.1f));
            float hDealt = 0.85f * (1f - Mathf.Exp(-_dealt / 1.6f));
            float hNear = 0.55f * (1f - Mathf.Exp(-_near / 1.5f));
            float hNearby = 0.60f * (1f - Mathf.Exp(-_nearby / 3.0f));
            Heat = 1f - (1f - hFire) * (1f - hTaken) * (1f - hDealt) * (1f - hNear) * (1f - hNearby);

            float target = Mathf.Max(Heat + (sprinting ? 0.10f : 0f), externalFloor);
            target = Mathf.Clamp(target, 0.03f, Mathf.Max(0.03f, cap));
            float rate = target > Value ? attackPerSecond : releasePerSecond;
            Value = Mathf.MoveTowards(Value, target, rate * dt);
        }
    }
}
