using UnityEngine;

namespace LR2.AI
{
    /// <summary>
    /// 12-22: the player does not play the same way all the time, the fitted bot did. Between 10 s windows the player's aim error, pitch, look
    /// rhythm and stillness spread 1.3 to 2.2 times as far as the bot's, and that sameness is what the classifier of the HLI saw once
    /// the averages were right (Tools/hli3/v32.py moved). So every fitted bot plays from its own copy of the profile, whose habits drift: one part
    /// is drawn for the match, one for every life, one for a moment of 10 to 25 s. Off while moodSec is 0 (all other bot kinds, old profiles).
    /// </summary>
    public sealed class FitMood
    {
        private const int Groups = 8;                    // look, look speed, pitch, aim, reaction, trigger, stops, keys
        private readonly float[] _match = new float[Groups], _life = new float[Groups], _z = new float[Groups];
        private HumanBehaviorProfile _base, _own;
        private float _until;
        private bool _matchDrawn;
        private float _pitch, _pitchGoal, _pitchAt;

        private static float Gauss()
        {
            float u = Mathf.Max(1e-6f, Random.value);
            return Mathf.Clamp(Mathf.Sqrt(-2f * Mathf.Log(u)) * Mathf.Cos(2f * Mathf.PI * Random.value), -2.5f, 2.5f);
        }

        /// <summary>A new life: a new mood starts with it.</summary>
        public void NewLife()
        {
            for (int i = 0; i < Groups; i++) _life[i] = Gauss();
            _until = 0f;
        }

        /// <summary>How far the view hangs lower (+) or higher (-) than usual in this mood, in degrees; it glides there at 3 deg a second.</summary>
        public float PitchDeg(float now)
        {
            float dt = Mathf.Clamp(now - _pitchAt, 0f, 0.5f);
            _pitchAt = now;
            _pitch = Mathf.MoveTowards(_pitch, _pitchGoal, 3f * dt);
            return _pitch;
        }

        /// <summary>The profile as this bot plays it right now.</summary>
        public HumanBehaviorProfile Of(HumanBehaviorProfile p, float now)
        {
            if (_base != p || _own == null) { _base = p; _own = p.Copy(); _until = 0f; }
            if (!_matchDrawn)
            {
                _matchDrawn = true;
                for (int i = 0; i < Groups; i++) _match[i] = Gauss();
                NewLife();
            }
            if (now < _until) return _own;
            _until = now + Mathf.Clamp(p.moodSec * Mathf.Exp(0.4f * Gauss()), 4f, 60f);
            for (int i = 0; i < Groups; i++) _z[i] = 0.45f * _match[i] + 0.45f * _life[i] + 0.77f * Gauss();       // variances .2 + .2 + .6

            float look = Mathf.Exp(p.moodLook * _z[0]), speed = Mathf.Exp(p.moodLookSpeed * _z[1]);
            _own.scanInterPanMedianSec = p.scanInterPanMedianSec * look;
            _own.scanRestMedianSec = p.scanRestMedianSec * look;
            _own.offCombatStillHoldMedianSec = p.offCombatStillHoldMedianSec * look;
            _own.scanMainSeqK = p.scanMainSeqK * speed;
            _own.scanPanStepMedianDeg = p.scanPanStepMedianDeg * speed;

            _pitchGoal = p.moodPitchDeg * _z[2];

            float aim = Mathf.Exp(p.moodAim * _z[3]);
            _own.sigmaAlongFactor = p.sigmaAlongFactor * aim;
            _own.correctionLimitDeg = p.correctionLimitDeg * aim;
            _own.stillDeadzoneDeg = p.stillDeadzoneDeg * Mathf.Sqrt(aim);
            _own.aimLowSdDeg = p.aimLowSdDeg * aim;
            _own.trackingLagSec = p.trackingLagSec * Mathf.Sqrt(aim);
            _own.reactMu = p.reactMu + 0.5f * p.moodAim * _z[4];

            float fire = Mathf.Exp(p.moodFire * _z[5]);
            _own.sprayHoldSec = p.sprayHoldSec * fire;
            _own.sprayGapSec = p.sprayGapSec * fire;
            _own.tapGapSec = p.tapGapSec * fire;
            _own.tapDistMid = p.tapDistMid * Mathf.Sqrt(fire);

            float stop = Mathf.Exp(p.moodKeys * _z[6]), keys = Mathf.Exp(p.moodKeys * _z[7]);
            _own.stopProbNear = Mathf.Clamp01(p.stopProbNear * stop);
            _own.stopProbFar = Mathf.Clamp01(p.stopProbFar * stop);
            _own.adsRangeMeters = p.adsRangeMeters * Mathf.Sqrt(stop);
            _own.strafeSwitchHz = p.strafeSwitchHz * keys;
            _own.fightFwdKeepProb = Mathf.Clamp01(p.fightFwdKeepProb * keys);

            // the habits of HumanBehaviorProfile.Habits.cs drift along with their group
            _own.scanSprintMainSeqK = p.scanSprintMainSeqK * speed;
            _own.scanSteerGlide = p.scanSteerGlide * speed;
            if (p.scanMicroProb < 1f) _own.scanMicroProb = Mathf.Clamp01(p.scanMicroProb / look);
            _own.adsRaiseErrMedianDeg = p.adsRaiseErrMedianDeg * Mathf.Sqrt(aim);
            _own.keySideHoldSec = p.keySideHoldSec / Mathf.Sqrt(keys);
            _own.fightForwardShare = Mathf.Min(0.9f, p.fightForwardShare * keys);
            _own.fightForwardShareAimed = Mathf.Min(0.6f, p.fightForwardShareAimed * keys);
            _own.fightSideGapSec = p.fightSideGapSec * stop;
            _own.fightSideGapSightsSec = p.fightSideGapSightsSec * stop;
            return _own;
        }
    }
}
