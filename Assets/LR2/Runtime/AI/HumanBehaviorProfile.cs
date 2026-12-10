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

        /// <summary>
        /// B206 (Dec 10): roaming look-around model fitted to the 5_Tokey_2aiA session (stable across all three of the
        /// player's sessions). When no enemy is in view the fitted bot pans like the player: about one pan a second
        /// (lognormal size, median ~35 deg; peak speed median ~295 deg/s), a slowly drifting, rarely still view between pans,
        /// a look direction that sits well off the run direction (median ~45 deg, which also turns movement into strafing),
        /// a look behind a few times a minute, and a narrower, slower scan while sprinting. Off keeps the older glance logic.
        /// </summary>
        public bool scanLook = false;
        public float scanPanAmpMedianDeg = 35f;
        public float scanPanAmpSigma = 0.70f;
        public float scanPanPeakVelMedian = 295f;
        public float scanPanPeakVelSigma = 0.45f;
        /// <summary>Time between the end of one pan and the start of the next (lognormal median and sigma).</summary>
        public float scanInterPanMedianSec = 0.55f;
        public float scanInterPanSigma = 0.70f;
        /// <summary>Slow view drift between pans: an Ornstein-Uhlenbeck velocity (sd in deg/s, correlation time in s).</summary>
        public float scanDriftSdDegPerSec = 20f;
        public float scanDriftTauSec = 0.25f;
        /// <summary>Chance that the time between two pans is a focused hold (drift cut to 15 %).</summary>
        public float scanHoldProb = 0.20f;
        /// <summary>Spread (Laplace scale) of the look offset from the run direction when not sprinting.</summary>
        public float scanOffsetSpreadDeg = 60f;
        public float scanCenterProb = 0.20f;
        public float scanBehindRatePerMin = 5f;
        public float scanSprintMaxOffsetDeg = 30f;
        public float scanSprintPanScale = 0.55f;
        /// <summary>Hand jitter between pans (deg, AR(1) with a 30 ms time constant, mostly 4-12 Hz).</summary>
        public float scanJitterDeg = 0.12f;
        public float scanPitchSdDeg = 3.0f;
        /// <summary>
        /// Vertical part of a sideways pan ("dy", user 12-10 17:55). 2222 of the player's pans (2aiA + 3hjH): the pitch change
        /// is about 0.37 * sqrt(pan size) at the median (1.6 deg on a 20 deg pan, 4 deg on a 90 deg pan), heavy-tailed
        /// (|dy/dx| p90 0.21 vs the bots' 0.13), drifts down on average (+0.6 to +0.8 deg either way) and the path bows by
        /// ~2.2 % of the pan size (p90 6.5 %). Laplace scale = scanPanDyScale * sqrt(size).
        /// </summary>
        public float scanPanDyScale = 0.53f;
        public float scanPanDownBiasDeg = 0.6f;
        public float scanPanBowMedian = 0.022f;
        public float scanPanBowSigma = 0.85f;
        /// <summary>Pitch drift between pans as a share of the yaw drift (the player's pitch share there is 0.24 vs 0.15).</summary>
        public float scanDriftPitchRatio = 0.30f;
        /// <summary>Chance a pan goes to the threat direction (target's last known spot, a recent noise, the brain's look point),
        /// which keeps crosshair placement good while scanning (player's median crosshair-to-enemy angle at first sight: 16 deg).</summary>
        public float scanThreatProb = 0.35f;
        /// <summary>Share of the aim-height bias kept when aiming down sights (was a fixed 0.14).</summary>
        public float aimHeightAdsScale = 0.14f;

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
