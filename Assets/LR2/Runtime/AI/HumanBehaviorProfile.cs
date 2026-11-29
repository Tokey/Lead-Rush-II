using System;
using System.IO;
using UnityEngine;

namespace LR2.AI
{
    /// <summary>
    /// B157 / B183: Data-driven behavioral &amp; biomechanical parameters fitted offline from real human experiment sessions
    /// (<c>Tools/analyze_experiment_session.py</c> -&gt; <c>human_behavior_fit.json</c>). Defaults updated to the merged B183 Part E
    /// developer fit from session <c>2_bqnq</c> (used by <see cref="BotArchetype.HumanLike"/> and <see cref="BotArchetype.HumanFitted"/>;
    /// prior Balabit/ESTA literature defaults noted in comments).
    /// </summary>
    [Serializable]
    public class HumanBehaviorProfile
    {
        public string sourceSession = "2_bqnq_merged_part_e";
        public string fittedAtUtc = "";
        public int humanSamplesUsed = 36525;

        // Saccade / Fitts's Law & Balabit velocity curve (C1 constant-W fit reference; BotController uses W = 2*atan2(0.34, d))
        public float fittsA = 0.035f;          // prior literature: 0.065f
        public float fittsB = 0.0335f;         // prior literature: 0.042f
        public float betaA = 1.25f;            // prior literature: 2.0f
        public float betaB = 2.40f;            // prior literature: 3.3f

        // Log-normal visuomotor reaction latency (seconds = exp(mu + sigma * Z), clamped >= reactionFloorSec)
        public float reactMu = -1.00f;         // prior literature: -0.95f
        public float reactSigma = 0.45f;       // prior literature: 0.28f
        public float reactionFloorSec = 0.15f; // eliminates sub-120ms LLM/bot snaps

        // Trigger hesitation after reaching target cone + pre-fire rate (B183 Part E1/E2)
        public float triggerDelayMedianSec = 0.15f;
        public float triggerDelaySigma = 1.00f;
        public float preFireRate = 0.27f;

        // Anisotropic flick endpoint spread, undershoot bias, overshoot & corrective follow-up
        public float sigmaAlongFactor = 0.10f; // prior literature: 0.045f
        public float sigmaPerpRatio = 0.424f;  // prior literature: 0.44f
        public float overshootRate = 0.38f;    // prior literature: 0.16f
        public float correctiveSubmoveRate = 0.13f;

        // Recoil compensation lag (s) & open-loop gain (ADS vs hip)
        public float recoilLagSec = 0.16f;     // prior literature: 0.095f
        public float recoilCompGain = 0.85f;   // prior literature: 0.78f
        public float recoilCompGainHip = 0.95f;

        // Still-hand deadzone & intermittent human tracking (P1.1 & P1.2)
        public float stillDeadzoneDeg = 0.50f;
        public float stillHoldMedianSec = 0.06f;
        public float stillHoldSigma = 0.90f;
        public float offCombatDeadzoneDeg = 4.5f;
        public float offCombatStillHoldMedianSec = 0.35f;
        public float trackingLagSec = 0.20f;   // prior: 0.125f
        public float trackingReaimMinSec = 0.15f;
        public float trackingReaimMaxSec = 0.25f;
        public float holdImpulseRateHz = 5.0f;
        public float holdTremorDeg = 0.05f;

        // Movement, stopping to shoot, soft ADS & tactical timing
        public float strafeSwitchHz = 0.52f;   // prior: 1.25f (combat ADAD reversals/s)
        public float crouchDuty = 0.01f;       // prior: 0.16f (slides only; no hurt crouch)
        public float adsRangeMeters = 5.5f;    // prior: 9.0f (soft logistic midpoint)
        public float adsSlopePerM = 0.60f;
        public float adsCeiling = 0.94f;
        public float adsLeadMedianSec = 0.15f; // just-in-time ADS before shot (vs ~0.8s early)
        public float adsHoldIdleProb = 0.18f;
        public float preferredRangeMeters = 20.0f; // prior: 18.0f
        public float burstMean = 13.8f;        // prior: 4.5f (ADS burst shots)
        public float burstMeanHip = 9.7f;
        public float burstMeanClose = 7.0f;
        public float burstPauseSec = 0.80f;    // prior: 0.28f
        public float burstPauseSigma = 0.90f;
        public float reloadAmmoFrac = 0.45f;   // prior: 0.35f
        public float postBurstReloadDelayMin = 0.10f;
        public float postBurstReloadDelayMax = 0.40f;
        public float reloadWhileVisibleProb = 0.38f;
        public float stopToShootProb = 0.55f;
        public float keyReleaseLeadSec = 0.25f;

        // Crosshair placement, idle bouts, hit reactions & keyboard locomotion (P2.7-P2.10)
        public float aimHeightOffsetDeg = 1.8f;
        public float aimHeightOffsetSdDeg = 3.7f;
        public float offCombatPitchDownDeg = 3.5f;
        public float offCombatPitchSdDeg = 4.0f;
        public float idleBoutMedianSec = 0.64f;
        public float idleBoutMaxSec = 3.0f;
        public float hurtStrafeFlipProb = 0.73f;
        public float hurtCrouchProb = 0.0f;
        public float sprintShareNoCombat = 0.19f;
        public float jumpRatePerMin = 2.6f;
        public float slideRatePerMin = 0.5f;
        public float adsLeadSigma = 0.50f;
        public float headshotProb = 0.04f;
        public bool quantizeWasdInput = true;

        // Tier speed multipliers (Recruit, Regular, Hardened, Veteran)
        public float[] tierScale = { 0.72f, 0.90f, 1.00f, 1.15f };

        public float TierSkill(int diffIndex)
        {
            if (tierScale == null || tierScale.Length == 0) return 1f;
            return Mathf.Clamp(tierScale[Mathf.Clamp(diffIndex, 0, tierScale.Length - 1)], 0.45f, 1.6f);
        }
    }

    public static class HumanBehaviorProfileLoader
    {
        private static HumanBehaviorProfile _cached;
        private static bool _loaded;

        public static HumanBehaviorProfile Current
        {
            get
            {
                if (!_loaded) Reload();
                return _cached ??= new HumanBehaviorProfile();
            }
        }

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
                    p.recoilCompGain = Mathf.Clamp(p.recoilCompGain, 0.25f, 1.15f);
                    p.recoilCompGainHip = Mathf.Clamp(p.recoilCompGainHip, 0.25f, 1.20f);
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
            _loaded = false;
        }
    }
}
