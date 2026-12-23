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
    public partial class HumanBehaviorProfile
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
        /// B206 (Dec 10): the player's roaming look-around (5_Tokey_2aiA; the same in 3hjH and Rq4f). With no enemy in view the
        /// fitted bot's view moves only in discrete hand movements separated by short rests, as with a mouse: ~64 pans a minute
        /// to a new sightline chosen by ray-casting (long sightlines and the threat direction win, walls lose; the look direction
        /// sits well off the run direction, which turns movement into strafing) and ~114 small corrections a minute (median 2.7
        /// deg, 0.1 s). Off keeps the older glance logic. v2 after the user's 12-10 18:04 review of v1 (walls, controller feel).
        /// </summary>
        public bool scanLook = false;
        /// <summary>Peak speed of every look movement = scanMainSeqK * size^scanMainSeqExp (deg/s), lognormal spread
        /// scanPanPeakVelSigma for pans (0.4 for corrections). Player (2aiA, 40 Hz flick fit): log10 intercept 1.35, slope 0.67,
        /// i.e. ~43 deg/s at 2.7 deg and ~250 deg/s at 36 deg.</summary>
        public float scanMainSeqK = 22.4f;
        public float scanMainSeqExp = 0.67f;
        public float scanPanPeakVelSigma = 0.45f;
        /// <summary>Time from the end of one pan to the next pan (lognormal); corrections fill the gap.</summary>
        public float scanInterPanMedianSec = 0.50f;
        public float scanInterPanSigma = 0.70f;
        /// <summary>Small corrections: lognormal size (player: median 2.7, p90 10.6 deg).</summary>
        public float scanMicroAmpMedianDeg = 2.7f;
        public float scanMicroAmpSigma = 1.05f;
        /// <summary>Chance a correction aims at the current look point (else a random hand movement).</summary>
        public float scanMicroCorrectProb = 0.6f;
        /// <summary>Vertical share of random corrections (player's pitch share of motion between pans: 0.24).</summary>
        public float scanMicroPitchRatio = 0.30f;
        /// <summary>Rest between movements (player: median 0.075 s, p90 0.33 s); scanHoldProb rests last 3x.</summary>
        public float scanRestMedianSec = 0.08f;
        public float scanRestSigma = 1.0f;
        public float scanHoldProb = 0.10f;
        /// <summary>Pan target choice: score = scanOpenWeight*ln(1 + sightline m) - offset/scanOffsetSpreadDeg
        /// - scanTurnCost*turn/90 (+ scanThreatBonus toward the threat, -4 below scanMinSightM); softmax at scanChoiceTemp.</summary>
        public float scanOpenWeight = 1.0f;
        public float scanOffsetSpreadDeg = 60f;
        public float scanTurnCost = 0.6f;
        public float scanThreatBonus = 1.2f;
        public float scanMinSightM = 2.0f;
        public float scanChoiceTemp = 0.6f;
        public float scanBehindRatePerMin = 5f;
        /// <summary>Turns bigger than this are two swipes with a 80-150 ms mouse lift between them.</summary>
        public float scanSplitDeg = 100f;
        public float scanSprintMaxOffsetDeg = 30f;
        /// <summary>Hand tremor on top of everything (deg, AR(1), 30 ms).</summary>
        public float scanJitterDeg = 0.04f;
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
        /// <summary>Share of the aim-height bias kept when aiming down sights (was a fixed 0.14).</summary>
        public float aimHeightAdsScale = 0.14f;
        /// <summary>B206: median delay (lognormal, sd 0.35) between the reason to stop firing and the trigger release; 0 = off
        /// (the old instant release). Gives the player's spray tails, no one-shot bursts and some shots into empty space.</summary>
        public float triggerReleaseLagSec = 0f;
        /// <summary>B206: vertical aim point by range, in degrees below the chest centre: aimLowFarDeg * max(0, 1 - aimLowDistM / d)
        /// plus a per-target Gaussian (aimLowSdDeg). Player 2aiA: 0.92 deg and 10 m (0.12 deg at 11.5 m, 0.46 at 20 m, 0.63 at
        /// 32 m, 0.74 at 50 m). Negative = off (the older per-bot aimHeightOffsetDeg bias at every range).</summary>
        public float aimLowFarDeg = -1f;
        public float aimLowDistM = 15f;
        public float aimLowSdDeg = 0.30f;
        /// <summary>B206: timed trigger presses (player 2aiA). Each press is a tap (held ~0.11 s, 1-2 rounds) or a spray (held
        /// ~1 s); the tap share grows with range: tapProbNear + (tapProbFar - tapProbNear) / (1 + exp(-(d - tapDistMid) /
        /// tapDistWidth)), i.e. ~15 % close, ~45 % at 20 m, ~85 % past 50 m. The next press follows a tap after ~55 ms and a
        /// spray after ~0.1 s (lognormal), with no fresh trigger delay while the target stays under the crosshair. Off when false
        /// (the older round-count bursts and fixed pauses).</summary>
        public bool pressModel = false;
        public float tapProbNear = 0.0f, tapProbFar = 1.0f, tapDistMid = 24.5f, tapDistWidth = 14f;
        public float tapHoldSec = 0.114f, tapHoldSigma = 0.20f;
        public float sprayHoldSec = 1.0f, sprayHoldSigma = 0.60f;
        public float tapGapSec = 0.055f, tapGapSigma = 0.70f;
        public float sprayGapSec = 0.10f, sprayGapSigma = 1.10f;
        /// <summary>B206: prior over the view's yaw offset from the run direction, in 15-degree bins (0-15 ... 165-180): the
        /// player's time shares (2aiA). Sprinting is straight or diagonal (W, W+A/D); walking adds strafing (A/D) and backing
        /// up (S). The pan score adds scanOffsetPriorWeight * ln(prior) in place of -offset / scanOffsetSpreadDeg; 0 = off.</summary>
        public float scanOffsetPriorWeight = 0f;
        /// <summary>B206 v3i05 (player 2aiA vs v3i04, 12-10): corrective sub-movements after flicks. The player makes 1.25 per
        /// flick (0/1/2/3+: 16/46/34/4 %), most often after small flicks; the bot made 0.78 (40 % none, rarely a second).
        /// A correction starts when the leftover error exceeds correctionLimitDeg, after correctionDelayMin-Max s; flicks
        /// shorter than correctionMinGoalDeg get none; casualCorrectionProb covers look-around flicks; secondCorrectionProb
        /// chains one more.</summary>
        public float correctionMinGoalDeg = 10f, correctionLimitDeg = 2.6f, correctionDelayMin = 0.09f, correctionDelayMax = 0.20f;
        public float casualCorrectionProb = 0f, secondCorrectionProb = 0f;
        /// <summary>Scan pans land off by a fraction of their size (sd scanPanEndErrFrac) and are then corrected after
        /// 50-120 ms with scanPostPanCorrProb (a second time with scanSecondCorrProb). Player: 0.64 secondary peaks per pan,
        /// 59 % of pans with one; bot v3i04 0.30 and 28 %.</summary>
        public float scanPanEndErrFrac = 0f, scanPostPanCorrProb = 0f, scanSecondCorrProb = 0f;
        /// <summary>While sprinting the view follows this share of the (0.25 s smoothed) run-direction turn, as the player's
        /// mouse steering does (slope 0.40); 0 = off (a world-fixed view between pans).</summary>
        public float scanSprintSteerGain = 0f;
        // v3i29: size range (deg) of one sprint-steer sub-movement; bot made 303 steer moves a minute vs the player's 215. 2.5 / 6 = old.
        public float scanSteerStepMinDeg = 2.5f, scanSteerStepMaxDeg = 6f;
        /// <summary>Hold tremor: pitch amplitude as a share of yaw (player 4-12 Hz tracking RMS pitch/yaw ~0.77; the old fixed
        /// ratio 0.67). tremorAfterFlicks keeps the tremor on in combat right after a flick (the old code muted it 0.22 s).</summary>
        public float holdTremorPitchRatio = 0.667f;
        public bool tremorAfterFlicks = false;
        /// <summary>Extra downward aim (deg) at every range, and a per-target vertical spread in metres (angle = atan(m / d)),
        /// added to aimLowFarDeg / aimLowSdDeg. Player tracking pitch error: -0.04/-0.16/-0.50/-0.61/-0.76 deg at
        /// 0-8/8-15/15-25/25-40/40+ m; first-shot vertical IQR 3.7/2.3/1.5/1.5/1.2 deg (bot v3i04 about half).</summary>
        public float aimLowBaseDeg = 0f, aimLowSdM = 0f;
        /// <summary>Stop-to-shoot by range (logistic in ln d): player stopped (&lt; 0.5 m/s) at 8/24/26/38/50 % of presses at
        /// 0-8/8-15/15-25/25-40/40+ m. stopByRange false = the flat stopToShootProb. Beyond noForwardFireBeyondM (0 = off)
        /// the bot does not walk forward while it fires or is about to (player W-only at press 5 %/1 % past 25 m).</summary>
        public bool stopByRange = false;
        public float stopProbNear = 0.05f, stopProbFar = 0.60f, stopDistMid = 22f, stopDistWidthLn = 0.6f;
        public float noForwardFireBeyondM = 0f;
        /// <summary>ADS hysteresis: once raised, sights stay up at least a lognormal adsMinHoldSec (sd 0.5) while an enemy is
        /// in view or was seen in the last 1.5 s (player holds median 1.25 s and raises 12.6 times a minute; bot 0.57 s and
        /// 24.8). Idle ADS only past idleAdsMinDistM. 0 = off.</summary>
        public float adsMinHoldSec = 0f, idleAdsMinDistM = 0f;
        // v3i06 (B206): the view offset from the run direction realised as the player's time share. With this
        // probability a pan samples its offset straight from scanOffsetPriorSprint/Walk (side by the longer
        // sightline, never a wall) instead of the score softmax, and its look point sits >= 12 m out so walking
        // parallax does not force a re-pick sooner for side offsets than for forward ones.
        public float scanOffsetPriorSample = 0f;
        // rests and gaps between pans while sprinting, as a share of the walking ones (player: view still 36 % of
        // sprint time vs bot 47 %, 30-150 deg/s 34 % vs 19 %)
        public float scanSprintRestScale = 1f;
        // v3i33 (sprint pans peak 295-304 deg/s over 0.30 s vs the player's 229 deg/s over 0.42 s): peak-speed scale for a
        // sprint look-around move; the duration follows, so the size is kept. 0.85 = old.
        public float scanSprintPeakScale = 0.85f;
        // v3i42: sprint-only main sequence (player sprint peaks ~21.5*size^0.64; the shared 18*size^0.78 is too steep for big sprint pans). K <= 0 = old (shared curve). No Random call. The profile must set scanSprintPeakScale 1.0 with it.
        public float scanSprintMainSeqK = 0f, scanSprintMainSeqExp = 0.64f;
        // keys: keep the last WASD direction until the wanted one is this many degrees past the 22.5 boundary
        // (bot key runs were half as long as the player's 0.15-0.3 s)
        public float keyHysteresisDeg = 0f;
        // magazine share below which the bot tops off once the enemy is gone (was fixed at 0.72; the player
        // reloads with a median of 6 of 30 rounds, 36 % of reloads empty)
        public float reloadTopOffFrac = 0.72f;
        // upper limit on the recoil pull per kick (0.96 kept the bot from ever over-pulling as the player does)
        public float recoilCompMax = 0.96f;
        // 12-22 B1 to B4 (HLI v3 evaluation, bots.md F6, F8, F15; check2 C16-C18). Every default is the old behaviour; only the
        // fitted JSON turns them on, so the RESEARCH and PRO subtypes (built in code) do not change.
        // B1 (check2 C17, player MK18 frames: sprays 1.16 s, bot 0.81): a press stays down until its drawn end. Once the enemy
        // is gone (out of view, dead, or the aim over 25 deg off) the finger lifts after a lognormal draw with this median (s)
        // (player, sprays released with no enemy in view: 0.36 s median, 0.64 s p90; the draw median is 0.45 because the planned
        // end cuts it, which gives about 0.36 s median and 0.7 s p90). 0 = old (the fire gate is asked every frame).
        public float pressLatchTailMedianSec = 0f;
        public float pressLatchTailSigma = 0.5f;
        // B2 (check2 C16, player sprint events: median 0.83 s, p90 2.36, 15 % under 0.3 s; bot 0.48 s, 38 %): each sprint draws
        // a lognormal minimum length. Until then a path corner or a visible enemy does not end it; a shot, the sights, a
        // reload, a wall or a path behind does. Median and sigma fitted so that the bot's own recorded sprints, extended by
        // the draw, give the player's lengths. 0 = old.
        public float sprintRunMedianSec = 0f;
        public float sprintRunSigma = 0.8f;
        public float sprintCornerMaxSec = 0.6f;      // longest time the keys are bent forward through one corner (a safety limit, not from the recordings)
        // B3 (bots.md F8, player MK18 recoil rows: first-round pitch error -0.42 deg, bot -0.93). No new press while the view
        // is more than this below the aim point and still moving up (waits 0.25 s at most). 0 = old.
        public float recoilPressBelowDeg = 0f;
        // from this many rounds of a string the pitch rests this far below the aim point, drawn per string (player rounds
        // 6-12: median -0.54 deg, quartiles -1.08 and 0.00). Shots 0 or less = old (corrected to 0).
        public int recoilRestFromShot = 0;
        public float recoilRestBelowDeg = 0.7f, recoilRestBelowSdDeg = 0.5f;
        // pull multiplier on rounds 3-5 (player pulls .37 .61 .49 deg against a .37 kick). Not bound by recoilCompMax. 1 = old.
        public float recoilEarlyPullGain = 1f;
        // B4 (player MK18 shot strings: share followed by a reload, by magazine sixths from empty to full .77 .76 .71 .50 .26
        // .00; last shot to reload 0.29 s median). One draw per string. Empty array = old (reloadAmmoFrac, reloadTopOffFrac).
        public float[] reloadProbByFill = new float[0];
        public float reloadDrawDelayMedianSec = 0.32f, reloadDrawDelaySigma = 1.25f;
        // extra crosshair height below the chest in hip fire past ~9 m (player tracks 1.4 deg low in hip, 0.4-0.8 in ADS)
        public float aimLowHipExtraDeg = 0f;
        // 12-12 (v3i29): player err50 by range 15-25 / 25-40 / 40+ m = 2.91 / 4.14 / 6.97 deg; bot 2.40 / 2.49 / 2.32 (flat; |yaw| at 40+ m 5.25 vs 1.67).
        [Tooltip("Tracking-sample noise SD (deg) added per metre of target range past trackNoiseFarStartM, yaw / pitch. 0 = old.")]
        public float trackNoiseFarGainDegPerM = 0f;
        public float trackPitchFarGainDegPerM = 0f;
        public float trackNoiseFarStartM = 20f;
        // v3i33 E_tremor (4-12 Hz / 0.5-4 Hz yaw-velocity ratio per tracking run). Bot run ratios depend on state: close or fast
        // targets 0.43-0.61, far or slow 0.20; the player is 0.30-0.37 everywhere. The knobs below flatten that. Defaults = old
        // behaviour; none adds a Random call.
        [Tooltip("Added to the tracking velocity match for targets faster than 6 deg/s lateral angular speed (ramps in over 8 deg/s). 0 = old.")]
        public float trackVelMatchFastGain = 0f;
        [Tooltip("Ceiling of the fast-target velocity match (used only when trackVelMatchFastGain > 0).")]
        public float trackVelMatchFastMax = 0.86f;
        [Tooltip("Scale on the tracking noise SD at range 0, easing to 1 at trackNearNoiseM. 1 = old.")]
        public float trackNearNoiseScale = 1f;
        public float trackNearNoiseM = 15f;
        [Tooltip("M: scale on the tracking re-aim interval at range 0, easing to 1 at trackNearNoiseM. 1 = old.")]
        public float trackNearReaimMult = 1f;
        [Tooltip("M: aim error (deg) that forces an immediate tracking re-aim at range 0, easing to 8.5 at trackNearNoiseM. 8.5 = old.")]
        public float trackNearResampleErrDeg = 8.5f;
        [Tooltip("N: added to the combat flick trigger per deg/s of tracking pursuit rate (s). 0 = old fixed 5.2 deg.")]
        public float flickTrigPerDegS = 0f;
        [Tooltip("N: after a flick on a moving target (pursuit over 8 deg/s) the view keeps the pursuit rate, with no still hold. false = old.")]
        public bool postFlickKeepPursuit = false;
        [Tooltip("Scale on hold tremor and impulse amplitude with a target in view, ramping in between holdTremorFarStartM and holdTremorFarFullM. 1 = old.")]
        public float holdTremorFarMult = 1f;
        public float holdTremorFarStartM = 12f;
        public float holdTremorFarFullM = 30f;
        // v3i07: share of pans that still sample the player's offset time shares when a threat is fresh (enemy seen < 3 s,
        // noise < 2 s); the rest keep the threat-weighted choice. Hunt and Investigate had looked along the path 65 % of the time.
        public float scanPriorUnderThreatProb = 0f;
        // size of the small look movements while sprinting, as a multiple of scanMicroAmp (player sprint view speed is
        // 30-150 deg/s 34 % of the time vs bots' 23 %, median 20 vs 11 deg/s)
        public float scanSprintMicroScale = 1f;
        // v3i29: scale on the scan's AR(1) hand tremor while resting (no pan/correction running). Player zero-speed frames 51 % sprint / 29 % walk vs bot 3 % / 17 %. 1 = old.
        public float scanSprintJitterScale = 1f, scanWalkJitterScale = 1f;
        // flick overshoots: smallest flick that can overshoot, and the overshoot size for flicks up to 18 deg as a share of
        // the flick (player overshoots 48 % of combat flicks, median 7 deg; bots 35 %, 4.7)
        public float overshootMinDeg = 5f;
        public float overshootSmallMaxFrac = 0.08f;
        // flick velocity shapes: shares of early-peak and late-peak profiles (the rest peak near the middle);
        // more of both widens the spread of time-to-peak (player SD 0.198, bots 0.152)
        public float ttpEarlyShare = 0.17f, ttpLateShare = 0.28f;
        // v3i08: offsets drawn from the time-share table per sampled pan (1-4). With 2+, the draws compete on sightline,
        // turn size and closeness to a known threat, so the view still tends toward where enemies come from (bots
        // acquired targets 25-29 deg off the crosshair vs the player's 16) while the offsets stay close to the table.
        public int scanPriorDraws = 1;
        // v3i24: share of offset-table pans that step from the current view instead of drawing a fresh offset. The player's
        // roaming pans are lognormal, median 36 deg (p25 23, p75 62, p90 92; sigma ~0.73); independent draws from the
        // share table plan pans with median ~51 deg (bot measured 44 vs 36, 3482 vs 2853 deg/min). The step size is
        // lognormal (scanPanStepMedianDeg, scanPanStepSigma), the side picked by openness plus scanPanStepPriorWeight x
        // ln(time share of the offset it lands on). 0 = old.
        [Tooltip("Share of look-around pans that step from where the bot looks now (size from the player's pan sizes) " +
                 "instead of jumping to a fresh offset from the share table. 0 = old.")]
        public float scanPanStepProb = 0f;
        // v3i29: multiplier on the corrective share (style 1, two sub-movements) of the pan style table, renormalised in the roll. Player multi-peak roam events 21 % vs bot 13 %. 1 = old.
        public float panCorrectiveBoost = 1f;
        // v3i29: step-pan share while sprinting; step pans pull sprint view offsets to 0-15 deg (51 % of time vs 32 % asked; view spread 10 vs 28 deg). -1 = use scanPanStepProb (old).
        public float scanSprintPanStepProb = -1f;
        public float scanPanStepMedianDeg = 36f, scanPanStepSigma = 0.8f, scanPanStepPriorWeight = 1f;
        // 12-22: the player's next turn goes on to the side of the last one in 0.56 of the cases (8 matches of today, 0.52 before), the
        // bots' in 0.37 to 0.41: they look left, right, left. Added to the score of every candidate on the side of the last pan; 0 = old
        public float scanSameSideBonus = 0f;
        // 12-22: habits that drift per match, per life and every moodSec seconds (FitMood); 0 = always the same, as before. moodPitchDeg is an SD in
        // degrees, the others are SDs of the natural logarithm of a factor on: look pauses, look speed, aim error, trigger times, stops and keys
        public float moodSec = 0f, moodLook = 0.35f, moodLookSpeed = 0.15f, moodPitchDeg = 3.5f, moodAim = 0.5f, moodFire = 0.35f, moodKeys = 0.35f;

        /// <summary>A copy of its own (the lists stay shared, nobody writes into them).</summary>
        public HumanBehaviorProfile Copy() => (HumanBehaviorProfile)MemberwiseClone();
        // v3i42: sprint-only step-pan size (median deg, lognormal sigma). Median <= 0 = old (shared with walking). Same Gauss() call count.
        public float scanSprintPanStepMedianDeg = 0f, scanSprintPanStepSigma = 0.6f;
        // v3i24: walking with an enemy out of view but recently seen (85 % of the player's walking time is within 3 s of a
        // sighting), the bot's Engage goal looked level at the last known spot: pitch p50 1.6-2.0 deg vs the player's 3.7-5.0.
        [Tooltip("Share of the off-combat look-down (offCombatPitchDownDeg + wander) also applied while hunting an enemy that " +
                 "is out of view. 0 = old.")]
        public float engageUnseenPitchFrac = 0f;
        // wf46 patch B: share (0-1, deterministic accumulator, no Random) of Engage episodes in which the bot has not itself
        // seen the enemy for engageHeardLookOwnSeenSec (only heard or teammate info) where it skips the wide look toward the
        // last known spot. 0 = old behaviour.
        public float engageHeardLookSkipFrac = 0f;
        public float engageHeardLookOwnSeenSec = 1.5f;
        // 12-22: 1 = a shot that is only heard, or told by a teammate, does not count as seeing the enemy. Since the guns start with a bare
        // muzzle they are heard at 70 m instead of 24.5 m, and every shot anywhere held the bot in the fight goal: 70 % of its time against 58 %
        // before, walking at 3 m/s (sprint share 0.15, the player 0.27). With 1 it runs to the sound and fights whom it sees or who hits it. 0 = old.
        public float heardIsNotSeen = 0f;
        // v3i25: walking in the 1-3 s after an enemy was in view the player pans 49 times a minute (62 later, 69 in the first
        // second); the bot's look-around pans at one rate (76 and 74). Multiplies the walking gap between pans while an enemy
        // was seen < 3 s ago or a noise heard < 2 s ago. 1 = old.
        [Tooltip("Scale on the gap between look-around pans while walking with a fresh threat (enemy seen < 3 s ago, noise " +
                 "< 2 s ago). 1 = old.")]
        public float scanThreatInterPanScale = 1f;
        // v3i25: walking-only scale on the gap between pans (scanSprintRestScale also scales sprint rests, so the walking
        // rate gets its own knob; bot 74 pans a minute walking long after a sighting vs the player's 62). 1 = old.
        public float scanWalkInterPanScale = 1f;
        // wf46: true = the gap between look-around pans uses the sprint scale (scanSprintRestScale, no walk or threat scale)
        // only while the bot really sprints (Soldier.IsSprinting, or within scanSprintGraceSec after). The intent flag
        // _noCombatSprintActive alone no longer counts. When sprint starts while a longer gap is pending, the pan comes at the
        // time the sprint gap would have given. false = old behaviour exactly (same Random/Gauss order).
        public bool scanGapNeedsActualSprint = false;
        public float scanSprintGraceSec = 0.4f;
        // candidate H (12-13): while walking (not sprint-scanning), a new look-around pan starts once the view has drifted
        // this far from the held look point. 15 = old behaviour exactly. G showed the walking-turn surplus comes from how
        // readily the bot re-aims when its look target moves, not from where it looks.
        public float scanWalkRepanDriftDeg = 15f;
        // review 12-12: the v3i25 threat bearing as an extra step-pan candidate (under a fresh threat) ran without a knob, so a
        // profile scored before it would behave differently. Off = old (v3i25 and earlier as scored).
        [Tooltip("With a fresh threat, the enemy's bearing is also a step-pan candidate (one pan can reach it). Off = old.")]
        public bool scanStepPanThreatCandidate = false;
        // upper limit of the tracking velocity match after the tier factor (was fixed at 0.86)
        public float trackingVelMatchMax = 0.86f;
        // v3i09: look-around (casual) flicks timed from the player's main sequence (scanMainSeqK, scanMainSeqExp) and no
        // longer speed-capped at 185/240 deg/s (bots spent 23 % of lost-contact walking time on that plateau, player 6 %)
        public float casualFlickMainSeq = 0f;
        // v3i09: scales the dead-still holds after a flick lands (0.065-0.125 s, and 0.28-0.78 s within 4.5 deg); the
        // player keeps moving through small corrections (1.23 sub-movements per flick, bot 0.94)
        public float postFlickStillScale = 1f;
        // v3i09: an offset drawn from the time-share table is kept relative to the run direction, not to a world point
        // (a point to the side drifts away fastest while moving, so wide offsets were re-panned soonest and under-held)
        public float scanPriorBodyRelative = 0f;
        // v3i09: how long sights stay up after losing sight of the target (player ADS 8 % of the 1.5 s after losing
        // sight, bot 24 %); 1.5 or more keeps the old behaviour
        public float adsHoldLostSightSec = 1.5f;
        // v3i09: keep the Engage combat strafe this long after losing sight (player A/D-only 27 % of that time, bot 13 %;
        // W-only 22 % vs 41 %); 0 = off
        public float lostSightStrafeSec = 0f;
        // v3i29 (sprint share 1-2 s after losing sight: bot .383 vs player .202; 0-0.5 s bot .088 vs .133, 0.5-1 s .239 vs .145): seconds after the target was last seen
        // during which an Engage bot does not sprint. < 0 = old (0.75 s for the fitted playstyle, else 2.0 s).
        public float sprintLostSightHoldSec = -1f;
        // v3i10: pre-fire, burst-pause and idle ADS only once the crosshair is within this many degrees of the target
        // (player: first shot a median 0.06 s after raising, 96 % of raises contain a shot; bot v3i09 0.23 s, 62 %); 0 = off
        public float adsMaxAimErrDeg = 0f;
        // v3i10: on an empty magazine, release the trigger and reload this long after the last shot (player median
        // 0.19 s from last shot to reload, bot 0.05 s); 0 = reload at once
        public float emptyReloadDelayMin = 0f, emptyReloadDelayMax = 0f;
        // v3i10: chance (scaled up with size, full at 24 deg+) that a flick or scan pan is made of two overlapping
        // sub-movements, so its speed trace has two peaks (player: 48 % of 15-40 deg and 59 % of 40-90 deg flicks have
        // 2+ peaks, bot v3i09 20 % and 24 %; roaming 4-12 Hz share 0.18 vs 0.08); 0 = off
        public float flickDualProb = 0f;
        // v3i14: sights stay up across a pause between bursts of up to this long (the player raises sights about once per
        // fight, evenly spaced: ADS-raise burstiness -0.27; bots lowered and re-raised within a fight, 0.0)
        public float adsKeepPauseSec = 0.45f;
        // v3i16 (user 12-11: "after a gunfight win the bot pans into a wall ... i look where i might find an enemy").
        // Player vs TOKEY FIT v3i14, roaming: view to the nearest hidden enemy 50 vs 60 deg (median), to the closest-bearing
        // enemy 19 vs 26 deg; error when an enemy comes into view 14 vs 33 deg; after a kill 52 vs 65 deg. Pan speed is not
        // the gap (pan peaks 127-136 vs 157 deg/s). All default to the old behaviour.
        public float postKillHoldFix = 0f;            // 1: only a NEW enemy in view ends the post-kill hold (not a remembered / heard one)
        public float postKillHoldNoTargetMin = 0f;    // >0: with no new enemy in view, hold the killing lane min..max s
        public float postKillHoldNoTargetMax = 0f;
        // 12-14 spawn orientation. Player, 180 respawns with no enemy in view (nda4 + 2aiA): first turn at p25/50/75
        // 0.38/0.43/0.47 s, first step at 0.62/0.70/0.80 s, view still 73 % of the first 0.5 s. Bots (v3i53-v3i55) turned at
        // 0.15 s and stepped at 0.25 s. 0 = old behaviour.
        public float spawnLookDelayMean = 0f;         // >0: after a respawn with no threat, the view stays still this long (s; normal with the sd below)
        public float spawnLookDelaySd = 0f;
        public float spawnMoveAfterLookMean = 0f;     // movement, sprint and jump keys start this long after the view starts moving (s)
        public float spawnMoveAfterLookSd = 0f;
        // 12-14 (v3i57/v3i58 situation study): the player starts a sprint 0.43 s (p10) to 0.66 s (p25) after the last shot; the bot did
        // at 0.15 / 0.30 s and carried the sprint flag in 21 % of the 0.4 s after a hip burst (player 3 %). Both > 0: sprint stays off for
        // uniform(min, max) s after the last own shot, drawn once per burst. 0 = old (0.16 s).
        public float sprintAfterShotMinSec = 0f;
        public float sprintAfterShotMaxSec = 0f;
        // 12-14: the enemy leaves view while the bot fires with the sights up. The player keeps the view on that spot (first move over
        // 5 deg after 0.61 / 0.93 / 1.19 s, p25/50/75), keeps firing (80 % of the first 0.5 s, 39 % of the next), strafes or stands and
        // presses forward 6 % / 15 % / 28 % / 44 % in the four half seconds after; the bot turned after 0.28 s and pressed forward 48-81 %.
        public float lostSightAdsHoldMedianSec = 0f;  // > 0: the view stays on the last aim direction this long (lognormal median, s)
        public float lostSightAdsHoldSigma = 0.45f;
        public float lostSightAdsFireFrac = 0f;       // > 0: the burst keeps firing for this share of the hold (0.24-1.3 s) at the held spot
        public float lostSightAdsFwdAfterMin = 0.4f;  // no forward key and no sprint until the hold ends plus uniform(min, max) s
        public float lostSightAdsFwdAfterMax = 1.2f;
        // 12-14: any other loss of sight. The player presses forward 21-35 % of the first 0.5 s (bot 59-61 %) and sprints 2-17 % (bot 38-42 %).
        public float lostSightSettleProb = 0f;        // chance of a pause without forward key or sprint after sight is lost
        public float lostSightSettleMinSec = 0.25f;   // its length, uniform(min, max) s
        public float lostSightSettleMaxSec = 0.65f;
        public float occludedLookToRoute = 0f;        // 1: an off-combat look point behind a wall becomes the last corner of the
                                                      //    nav route toward it that the bot can see (where the enemy would come out)
        public float threatViaRouteCorner = 0f;       // 1: the scan's threat direction is that route corner, not the straight line
        public float scanMinThreatSightM = 0f;        // >0: drop a threat scan direction whose sightline is shorter than this
        // v3i16 grenades (user 12-11: "my grenades are a bit more thoughtful"). Player vs FIT v3i14: enemy in view at the throw
        // 38 vs 58 %; speed at the throw 0.4-0.7 vs 3.4 m/s; a quarter of throws follow the previous one within 0.8 s (bot 6.8 s);
        // nearest enemy p75 32 vs 24 m; 6 vs 4.6 throws/min; kills per throw about the same (0.10-0.14 vs 0.15).
        public float grenadeVisibleThrowScale = 1f;   // throw chance with the target in view
        public float grenadeHiddenThrowScale = 1f;    // throw chance at a target that just went behind cover
        public float grenadeMaxDistM = 30f;
        public float grenadeFollowupProb = 0f;        // chance a throw is followed by a second one 0.6-1.1 s later
        public float grenadeStopSec = 0f;             // stand (nearly) still this long from the throw decision
        // 12-14 grenade timing by fight state (throws per minute spent in the state, player / bot v3i57+v3i58): enemy in view and own shot
        // under 0.5 s ago 2.5 / 4.3 (at 12-30 m 2-3 / 6-10); in view, shot 0.5-1.5 s ago 12.9 / 5.2; out of view under 1 s 7.1 / 2.9;
        // out of view 1-3 s 9.2 / 5.4. Multipliers on the throw chance of one check; 1 = old.
        public float grenadeFiringScale = 1f;
        public float grenadeAfterShotScale = 1f;
        public float grenadeLostFreshScale = 1f;
        public float grenadeLostScale = 1f;
        public float grenadeSprintScale = 1f;     // 12-14 K: scale on the throw chance while sprinting (player: 2 % of throw decisions at a sprint)
        public float postKillNoFwdProb = 0f;      // 12-14 K: after a kill with no new enemy in view, chance of a pause without forward key or sprint
        public float postKillNoFwdMinSec = 0.4f;
        public float postKillNoFwdMaxSec = 1.0f;

        // 12-11 (user: "the pan looks too perfect and smooth"): 3211 of the player's roaming pans against 1133 TOKEY FIT pans.
        // Same peak speed, size and duration, but the player has more corrective pans (22 vs 13 %, 10 % of small pans and
        // 25 % of pans over 30 deg; the bot ~13 % at every size), a flatter mean speed curve (plateau 0.71 vs 0.79 of the
        // peak), more speed noise inside a pan (p10 0.16 vs 0.11) and more pitch wobble (0.089 vs 0.063 of the yaw speed).
        [Tooltip("1: each roaming pan takes one of the player's four measured styles (smooth / corrective / abrupt / snap, " +
                 "shares by pan size) with that style's speed curve, instead of one minimum-jerk bell. 0 = old.")]
        public float panStyleMix = 0f;
        public float panCorrectiveSpeed = 0.7f;       // corrective pans peak this much slower (player 206 vs ~300 deg/s)
        public float panRateNoise = 0f;               // SD of the AR(1) speed noise inside a pan (0.12 brings p10 CV to 0.16)
        public float panRateNoiseTauSec = 0.05f;
        public float panPitchWobbleFrac = 0f;         // pitch wobble amplitude during a pan, as a share of its size
        // 12-11 (v3i19, top tell M_burst_ads since v3i03): the player raises sights 18 times per 120 s, the bot 30. Inside
        // fights they match (1.26 vs 1.36 raises per fight); the extra raises are blips. The bot's sights drop for ~0.12 s
        // and come straight back as its target flickers in and out of sight at cover edges: 27 % of bot raises come within
        // 0.3 s of a lower (player 3 %), 41 % with no enemy in view (player 13 %), and only 24 % of those lead to a shot.
        [Tooltip("True: a raise never starts while the target is out of sight (sights already up may stay up). False = old.")]
        public bool adsNoRaiseUnseen = false;
        public float adsLowerDebounceSec = 0f;        // sights come down only after the bot wanted them down this long (0 = old)
        public float adsReRaiseGapSec = 0f;           // after the sights come down, no new raise for a lognormal gap (median; 0 = old)
        public float adsErrKeepDeg = 0f;              // once up, the sights tolerate this aim error before the 12 deg gate drops them (0 = old)
        // 12-11 (v3i21, the detector's top feature `fwd`, bot 0.54 vs player 0.38): in visible fights the player holds W
        // (alone or with A/D) 20 % of the time and 8 % with sights up, strafes on pure A/D 47 %, and backs off with S 8 %.
        // The bot: 37 % / 31 % forward, 34 % A/D only, 1-3 % S. It kept 60 % of its path move under the strafe, and the
        // 8-way key snap turned that into W+A or W+D.
        [Tooltip("Per strafe segment in a visible fight: chance the path's forward push is kept (1 = old); otherwise the " +
                 "segment is A/D only or standing.")]
        public float fightFwdKeepProb = 1f;
        public float fightFwdKeepProbAds = -1f;       // the same while the sights are up (< 0 = fightFwdKeepProb)
        public float fightBackProb = 0f;              // per strafe segment in a visible fight: back off with S (0 = old)
        public float fightBackSideProb = 0.5f;        // a back-off segment that has a strafe side presses S+A/D (else S alone)
        public float fightStripStrafeProb = 0f;       // a stripped segment that would have been W alone strafes A/D instead
        // v3i33 (wf_a1a621c0-aaa verifier: the substitute is rolled against the hip threshold only, so a segment stripped by the
        // lower sights-up threshold stands still; visible key_none bot .33 vs player .245): true = roll the substitute against
        // the threshold in force when the segment starts (sights-up or lost-sight keep). false = old (hip threshold).
        public bool fightStripStrafeAtCurrentKeep = false;
        // v3i38 (fire given visible: player .51, bot .43-.45, lost mostly at 25 m+ sights up 1-6 deg off): the metric on-target fire
        // gate widens by this many metres per metre of range past fireGateFarStartM (0 = old); frames only this lets fire do not brake.
        public float fireGateFarGainMPerM = 0f;
        public float fireGateFarStartM = 15f;
        // v3i38: a burst keeps firing at the last seen spot this long after sight is lost (player fire .285 at .25-.5 s, bot .21). 0.24 = old.
        public float lostSightFireSec = 0.24f;
        // v3i29 (lost-sight fwd 0-0.5 s .56 bot vs .34 player, 0.5-1 s .66 vs .47, 1-2 s .66 vs .55; W-only .275 vs .160, .352 vs .223, .369 vs .266): the fight key mix
        // also shapes the lost-sight strafe (needs lostSightStrafeSec > 0). false = old (mix only while the target is visible).
        public bool fightKeyMixLostSight = false;
        public float fightFwdKeepProbLost = -1f;      // forward-keep threshold during the lost-sight strafe (< 0 = the same threshold as when visible: ADS one if aiming, else fightFwdKeepProb)
        // 12-11 (v3i21, detector features back / key_S): the bot taps S for 0.12-0.23 s (mostly S+A/D while roaming, when the
        // path runs behind-diagonal to the view) in 86 % of 10 s windows; the player presses S alone for 0.4-0.5 s in 52 %.
        [Tooltip("At the key snap: S goes down only after the move has wanted it this long; meanwhile the S is dropped " +
                 "(A/D or nothing). Deliberate back-offs are exempt. 0 = old.")]
        public float backKeyMinSec = 0f;
        public float backKeyAloneProb = 0f;           // per S press: hold S alone, without A/D (0 = old)
        // 12-11 (v3i23, detector feature w90): with the sights up the player almost never turns fast (p99 70 deg/s; bot 201).
        // Of their sights-up turns over 45 deg only 8 % still have the sights up at the peak speed (bot 79 %): they drop the
        // sights for a big turn. Their fast sights-up frames are tracking (78 % with an enemy in view; bot 49 %), and they
        // seldom raise mid-turn (16 % of fast sights-up frames within 0.3 s of a raise; bot 35 %).
        [Tooltip("With the sights up, a turn that still has more than this to go (yaw, deg) takes them down, unless the bot " +
                 "is firing at a visible enemy. 0 = old.")]
        public float adsDropTurnDeg = 0f;
        [Tooltip("While the view turns faster than this (deg/s) the sights come down and no raise starts, unless the bot is " +
                 "firing at a visible enemy. 0 = old.")]
        public float adsTurnRateLimit = 0f;
        // 12-12 (v3i29): sights-up frames at w>100 deg/s are 8.5x the player's; 42 % of them are within 0.3 s of a raise (player 16 %). adsTurnRateLimit exempts trackingTarget, so a raise during a flick to a visible target is not blocked. NOTE: v3i27_profile.json has adsTurnRateLimit and adsDropTurnDeg unset (0), so this is the only turn gate.
        [Tooltip("A raise of the sights is held off while the view turns faster than this (deg/s), and for adsRaiseSettleSec after it falls. No tracking exemption; sights already up, a live burst, forceAds and peeks are never affected. 0 = old.")]
        public float adsRaiseSettleRateDps = 0f;
        public float adsRaiseSettleSec = 0.25f;
        // 12-12 (v3i29): hip firing err50 at 0-15 / 15-30 / 30-50 m: player 4.55 / 3.00 / 3.42 vs bot 3.54 / 1.82 / 1.62; hip |pitch| 1.80 / 1.43 / 1.60 vs 0.85 / 0.96 / 0.92.
        [Tooltip("Multiplier on the tracking-sample noise (yaw and pitch SD) while the sights are not up. 1 = old.")]
        public float hipFireTrackNoiseScale = 1f;
        public float[] scanOffsetPriorSprint = { 0.383f, 0.078f, 0.186f, 0.343f, 0.009f, 0.001f };
        public float[] scanOffsetPriorWalk = { 0.179f, 0.034f, 0.106f, 0.150f, 0.032f, 0.124f, 0.233f, 0.013f, 0.015f, 0.019f, 0.010f, 0.084f };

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

        /// <summary>The text <see cref="Current"/> was read from, null for the built-in numbers. The match log compares the file with it.</summary>
        public static string LoadedText { get; private set; }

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
            crouchDuty = 0.006f, // 12-11: was 0.06 (6.2 crouches/min, 29 % of kills right after a crouch; the player 0.1-0.6/min, 0-3 %)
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
            // 12-22 (user: "bots did not use grenade ... fix that"): 0 since 12-10. About half of the fitted player's rate; the moments (after a
            // burst, just after the enemy left view, seldom at a sprint or while firing) are the measured ones, as no study gives them.
            grenadeRatePerMin = 3.0f,
            grenadeFollowupProb = 0.25f,
            grenadeFiringScale = 0.33f,
            grenadeAfterShotScale = 3.5f,
            grenadeLostFreshScale = 2.6f,
            grenadeLostScale = 2.0f,
            grenadeSprintScale = 0.15f,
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
            crouchDuty = 0.006f, // 12-11: was 0.04 (see ResearchBaseline)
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
        public static string FragmentsPath => Path.Combine(LR2.Game.ExperimentPaths.ProfilesRoot, "look_fragments.bin");   // LookFragments.cs
        public static string EditorFitPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "LR2_Experiments", "human_behavior_fit.json"));
        public static string PlayerFitPath => Path.Combine(Application.persistentDataPath, "LR2_Experiments", "human_behavior_fit.json");

        public static void Reload()
        {
            _loaded = true;
            LoadedText = null;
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
                    LoadedText = json;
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
            LoadedText = null;
            _loaded = false;
        }
    }
}
