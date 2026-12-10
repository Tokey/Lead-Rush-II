using System;
using System.IO;
using UnityEngine;

namespace LR2.AI
{
    public enum HumanBotSubtype
    {
        Research = 0,
        TokeyFit = 1,
        ProAggressive = 2
    }

    /// <summary>
    /// B157 / B183: Data-driven behavioral &amp; biomechanical parameters fitted offline from real human experiment sessions
    /// (<c>Tools/analyze_experiment_session.py</c> -&gt; <c>human_behavior_fit.json</c>). Stage 1 Tokey-Fit v2 defaults match
    /// session <c>4_Tokey_3hjH</c>, while <see cref="HumanBehaviorProfileLoader.ResearchBaseline"/> preserves the literature baseline.
    /// </summary>
    [Serializable]
    public class HumanBehaviorProfile
    {
        public string sourceSession = "4_Tokey_3hjH_tokey_fit_v15";
        public string fittedAtUtc = "2026-12-07T18:35:00+00:00";
        public int humanSamplesUsed = 28774;

        // Saccade / Fitts's Law & asymmetric velocity curve (betaA=3.95, betaB=2.95, Fitts dur=0.126-0.153s)
        public float fittsA = 0.084f;
        public float fittsB = 0.039f;
        public float betaA = 3.95f;
        public float betaB = 2.95f;

        // Log-normal visuomotor reaction latency (~0.32s median, 29.3% <140ms, biological gate=1.000)
        public float reactMu = -0.66f;
        public float reactSigma = 0.42f;
        public float reactionFloorSec = 0.175f;

        // Trigger hesitation after reaching target cone + pre-fire rate
        public float triggerDelayMedianSec = 0.018f;
        public float triggerDelaySigma = 0.28f;
        public float preFireRate = 0.45f;

        // Anisotropic flick endpoint spread, undershoot bias, overshoot & corrective follow-up
        public float sigmaAlongFactor = 0.070f;
        public float sigmaPerpRatio = 0.340f;
        public float overshootRate = 0.50f;
        public float correctiveSubmoveRate = 0.26f;

        // Recoil compensation lag (s) & open-loop gain (ADS vs hip -> 0.628 median pull gain)
        public float recoilLagSec = 0.115f;
        // 0.25 / 0.25 is what every fitted run (Dec 7-10) actually used: the file loader clamped the fitted 0.14 / 0.11
        // up to its old 0.25 floor. Kept equal to Data/Profiles/human_behavior_fit.json so builds without the file match.
        public float recoilCompGain = 0.25f;
        public float recoilCompGainHip = 0.25f;

        // Still-hand deadzone (~30.2-34.5% still-hand pauses) & smooth-pursuit tracking lag
        public float stillDeadzoneDeg = 1.02f;
        public float stillHoldMedianSec = 0.21f;
        public float stillHoldSigma = 0.58f;
        public float offCombatDeadzoneDeg = 6.60f;
        public float offCombatStillHoldMedianSec = 0.64f;
        public float trackingLagSec = 0.14f;
        public float trackingVelMatch = 0.70f;
        public float trackingReaimMinSec = 0.13f;
        public float trackingReaimMaxSec = 0.22f;
        public float holdImpulseRateHz = 5.2f;
        public float holdTremorDeg = 0.018f;

        // Movement, stopping to shoot, soft ADS & tactical timing
        public float strafeSwitchHz = 0.26f;
        public float crouchDuty = 0.002f;
        public float adsRangeMeters = 11.8f;
        public float adsSlopePerM = 0.26f;
        public float adsCeiling = 0.74f;
        public float adsLeadMedianSec = 0.15f;
        public float adsHoldIdleProb = 0.16f;
        public float preferredRangeMeters = 17.5f;
        public float burstMean = 25.0f;
        public float burstMeanHip = 24.0f;
        public float burstMeanClose = 26.0f;
        public float burstPauseSec = 0.18f;
        public float burstPauseSigma = 0.52f;
        public float reloadAmmoFrac = 0.46f;
        public float postBurstReloadDelayMin = 0.08f;
        public float postBurstReloadDelayMax = 0.26f;
        public float reloadWhileVisibleProb = 0.42f;
        public float stopToShootProb = 0.82f;
        public float keyReleaseLeadSec = 0.16f;

        // Crosshair placement, idle bouts, hit reactions, grenades & locomotion
        public float aimHeightOffsetDeg = 1.95f;
        public float aimHeightOffsetSdDeg = 2.45f;
        public float offCombatPitchDownDeg = 4.20f;
        public float offCombatPitchSdDeg = 2.9f;
        public float idleBoutMedianSec = 0.64f;
        public float idleBoutMaxSec = 3.0f;
        public float hurtStrafeFlipProb = 0.26f;
        public float hurtCrouchProb = 0.0f;
        public float sprintShareNoCombat = 0.90f;
        /// <summary>
        /// The behaviours fitted to the reference player: sprint-heavy wide roaming, split swipes, fast pre-aim, the
        /// flick-size buckets, fast close-range vision, 3.2 s anti-camp flanks. Until Dec 10 this was the hidden test
        /// sprintShareNoCombat &gt; 0.14 in 12 places, so tuning the sprint share (the HLI loop does) silently switched
        /// all of it on or off (review F7). Profiles loaded from JSON keep the default (on).
        /// </summary>
        public bool fittedPlaystyle = true;
        /// <summary>
        /// Size of the big overshoot on flicks over 38 degrees, as a multiple of the iter17 "whip" (45-96 % of the flick, up to
        /// 62 degrees). That whip copies a recorder artefact: the human's overshoot is measured against the nearest enemy when the
        /// flick starts, so a turn toward a different enemy logs as a huge overshoot (review F4, Dec 10). 1 keeps the iter17 fit;
        /// about 0.15 gives ordinary 7-14 % ballistic overshoots.
        /// </summary>
        public float largeFlickWhipScale = 1f;
        /// <summary>
        /// Chance that a new, unprimed target within 22 degrees of the crosshair gets the 22-58 ms "pre-aim" reaction, faster than
        /// any visual reaction to an unexpected target (review F5, Dec 10). Primed continuations (quick re-peeks of the same
        /// target, switches mid-fight) keep the fast path. 0.42 is the iter17 fit.
        /// </summary>
        public float unprimedFastPreAimProb = 0.42f;
        public float jumpRatePerMin = 1.6f;
        public float slideRatePerMin = 0.35f;
        public float grenadeRatePerMin = 5.35f;
        public float adsLeadSigma = 0.50f;
        public float headshotProb = 0.12f;
        public bool quantizeWasdInput = true;

        // Tier speed multipliers (Recruit Noob, Regular, Hardened, Veteran 1:1 Tokey, God Pro-Human)
        public float[] tierScale = { 0.48f, 0.80f, 0.95f, 1.00f, 1.42f };

        public float TierSkill(int diffIndex) => TierSkillContinuous(diffIndex);

        public float TierSkillContinuous(float tierF)
        {
            if (tierScale == null || tierScale.Length == 0) return 1f;
            if (tierScale.Length == 1) return Mathf.Clamp(tierScale[0], 0.45f, 1.65f);
            float t = Mathf.Clamp(tierF, 0f, tierScale.Length - 1);
            int i0 = Mathf.Clamp(Mathf.FloorToInt(t), 0, tierScale.Length - 1);
            int i1 = Mathf.Min(tierScale.Length - 1, i0 + 1);
            return Mathf.Clamp(Mathf.Lerp(tierScale[i0], tierScale[i1], t - i0), 0.45f, 1.65f);
        }
    }

    public static class HumanBehaviorProfileLoader
    {
        private static HumanBehaviorProfile _cached;
        private static HumanBehaviorProfile _researchBaseline;
        private static HumanBehaviorProfile _proStyle;
        private static bool _loaded;

        public static HumanBehaviorProfile Current
        {
            get
            {
                if (!_loaded) Reload();
                return _cached ??= new HumanBehaviorProfile();
            }
        }

        /// <summary>Published pre-Tokey literature baseline (Fitts, Meyer, Balabit/ESTA) used by HUMAN -> RESEARCH subtype.</summary>
        public static HumanBehaviorProfile ResearchBaseline => _researchBaseline ??= new HumanBehaviorProfile
        {
            sourceSession = "research_literature_baseline",
            fittedAtUtc = "2026-11-24T00:00:00+00:00",
            humanSamplesUsed = 0,
            fittsA = 0.088f,
            fittsB = 0.056f,
            betaA = 2.0f,
            betaB = 3.2f,
            reactMu = -0.92f,
            reactSigma = 0.34f,
            reactionFloorSec = 0.16f,
            sigmaAlongFactor = 0.06f,
            sigmaPerpRatio = 0.44f,
            overshootRate = 0.18f,
            recoilCompGain = 0.56f,
            recoilCompGainHip = 0.42f,
            stillDeadzoneDeg = 0.30f,
            stillHoldMedianSec = 0.095f,
            offCombatDeadzoneDeg = 0.38f,
            offCombatStillHoldMedianSec = 0.12f,
            trackingLagSec = 0.16f,
            trackingVelMatch = 0.62f,
            strafeSwitchHz = 0.65f,
            crouchDuty = 0.06f,
            adsRangeMeters = 9.0f,
            adsSlopePerM = 0.45f,
            adsCeiling = 0.82f,
            preferredRangeMeters = 20.0f,
            burstMean = 8.4f,
            burstMeanHip = 7.8f,
            burstMeanClose = 9.0f,
            burstPauseSec = 0.38f,
            reloadAmmoFrac = 0.45f,
            stopToShootProb = 0.35f,
            aimHeightOffsetDeg = 1.2f,
            aimHeightOffsetSdDeg = 3.2f,
            offCombatPitchDownDeg = 2.5f,
            offCombatPitchSdDeg = 3.2f,
            sprintShareNoCombat = 0.10f,
            fittedPlaystyle = false,
            jumpRatePerMin = 0.8f,
            slideRatePerMin = 0.25f,
            grenadeRatePerMin = 0f,
            headshotProb = 0.14f,
            tierScale = new[] { 0.72f, 0.86f, 0.96f, 1.04f, 1.32f }
        };

        /// <summary>Aggressive pro-style human subtype (tighter flicks, counter-strafe stops, cover-flush frags, headshot bias).</summary>
        public static HumanBehaviorProfile ProStyle => _proStyle ??= new HumanBehaviorProfile
        {
            sourceSession = "pro_aggressive_human_subtype",
            fittedAtUtc = "2026-12-07T04:30:00+00:00",
            humanSamplesUsed = 28774,
            fittsA = 0.056f,
            fittsB = 0.036f,
            betaA = 2.65f,
            betaB = 3.55f,
            reactMu = -1.28f,
            reactSigma = 0.28f,
            reactionFloorSec = 0.155f,
            preFireRate = 0.38f,
            sigmaAlongFactor = 0.068f,
            overshootRate = 0.26f,
            correctiveSubmoveRate = 0.32f,
            recoilCompGain = 0.90f,
            recoilCompGainHip = 0.70f,
            stillDeadzoneDeg = 0.32f,
            stillHoldMedianSec = 0.105f,
            trackingLagSec = 0.145f,
            trackingVelMatch = 0.72f,
            strafeSwitchHz = 0.74f,
            crouchDuty = 0.04f,
            adsRangeMeters = 10.5f,
            adsSlopePerM = 0.34f,
            adsCeiling = 0.82f,
            preferredRangeMeters = 18.5f,
            burstMean = 8.8f,
            burstMeanHip = 8.4f,
            burstMeanClose = 10.2f,
            burstPauseSec = 0.42f,
            reloadAmmoFrac = 0.30f,
            stopToShootProb = 0.68f,
            sprintShareNoCombat = 0.28f,
            fittedPlaystyle = true, // as before: 0.28 passed the old 0.14 test, so ProStyle uses the fitted flick buckets too
            jumpRatePerMin = 2.4f,
            slideRatePerMin = 0.75f,
            grenadeRatePerMin = 4.5f,
            headshotProb = 0.26f,
            tierScale = new[] { 0.74f, 0.90f, 1.02f, 1.12f, 1.44f }
        };

        public static string DataFitPath => Path.Combine(LR2.Game.ExperimentPaths.ProfilesRoot, "human_behavior_fit.json");
        public static string EditorFitPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "LR2_Experiments", "human_behavior_fit.json"));
        public static string PlayerFitPath => Path.Combine(Application.persistentDataPath, "LR2_Experiments", "human_behavior_fit.json");

        public static void Reload()
        {
            _loaded = true;
            _cached = TryLoadFile(DataFitPath) ?? TryLoadFile(PlayerFitPath) ?? TryLoadFile(EditorFitPath) ?? new HumanBehaviorProfile();
        }

        private static HumanBehaviorProfile TryLoadFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return null;
                var p = JsonUtility.FromJson<HumanBehaviorProfile>(json);
                if (p != null)
                {
                    p.fittsA = Mathf.Clamp(p.fittsA, 0.02f, 0.35f);
                    p.fittsB = Mathf.Clamp(p.fittsB, 0.01f, 0.20f);
                    p.betaA = Mathf.Clamp(p.betaA, 1.1f, 6.0f);
                    p.betaB = Mathf.Clamp(p.betaB, 1.2f, 8.0f);
                    p.reactSigma = Mathf.Clamp(p.reactSigma, 0.05f, 0.85f);
                    p.reactionFloorSec = Mathf.Clamp(p.reactionFloorSec, 0.08f, 0.35f);
                    p.recoilLagSec = Mathf.Clamp(p.recoilLagSec, 0.04f, 0.35f);
                    p.recoilCompGain = Mathf.Clamp(p.recoilCompGain, 0.05f, 1.15f);
                    p.recoilCompGainHip = Mathf.Clamp(p.recoilCompGainHip, 0.05f, 1.20f);
                    p.strafeSwitchHz = Mathf.Clamp(p.strafeSwitchHz, 0.15f, 4.5f);
                    p.preferredRangeMeters = Mathf.Clamp(p.preferredRangeMeters, 8f, 40f);
                    p.burstMean = Mathf.Clamp(p.burstMean, 2f, 25f);
                    p.burstPauseSec = Mathf.Clamp(p.burstPauseSec, 0.12f, 2.5f);
                    p.adsRangeMeters = Mathf.Clamp(p.adsRangeMeters, 1.5f, 25f);
                    Debug.Log($"[LR2] Loaded HumanBehaviorProfile from {path} (source={p.sourceSession}, samples={p.humanSamplesUsed})");
                    return p;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LR2] Failed parsing {path}: {ex.Message}");
            }
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _cached = null;
            _researchBaseline = null;
            _proStyle = null;
            _loaded = false;
        }
    }
}
