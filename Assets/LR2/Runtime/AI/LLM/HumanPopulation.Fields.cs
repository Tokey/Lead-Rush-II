// Written by Tools/llm_people_table.py from Data/LlmPeople/people.json. Do not edit by hand.
namespace LR2.AI.LLM
{
    public static partial class HumanPopulation
    {
        private static float Get(HumanBehaviorProfile p, int i)
        {
            switch (i)
            {
                case 0: return p.reactMu;
                case 1: return p.reactSigma;
                case 2: return p.reactionFloorSec;
                case 3: return p.unprimedFastPreAimProb;
                case 4: return p.triggerDelayMedianSec;
                case 5: return p.preFireRate;
                case 6: return p.fittsB;
                case 7: return p.fittsA;
                case 8: return p.sigmaAlongFactor;
                case 9: return p.sigmaPerpRatio;
                case 10: return p.overshootRate;
                case 11: return p.flickDualProb;
                case 12: return p.correctiveSubmoveRate;
                case 13: return p.scanPostPanCorrProb;
                case 14: return p.scanMainSeqK;
                case 15: return p.scanMainSeqExp;
                case 16: return p.scanPanPeakVelSigma;
                case 17: return p.stillDeadzoneDeg;
                case 18: return p.stillHoldMedianSec;
                case 19: return p.trackingLagSec;
                case 20: return p.trackingVelMatch;
                case 21: return p.trackingReaimMinSec;
                case 22: return p.trackingReaimMaxSec;
                case 23: return p.holdTremorDeg;
                case 24: return p.holdImpulseRateHz;
                case 25: return p.recoilCompGain;
                case 26: return p.recoilCompGainHip;
                case 27: return p.recoilLagSec;
                case 28: return p.recoilRestBelowDeg;
                case 29: return p.tapDistMid;
                case 30: return p.tapHoldSec;
                case 31: return p.sprayHoldSec;
                case 32: return p.tapGapSec;
                case 33: return p.sprayGapSec;
                case 34: return p.triggerReleaseLagSec;
                case 35: return p.pressLatchTailMedianSec;
                case 36: return p.stopProbFar;
                case 37: return p.stopProbNear;
                case 38: return p.strafeSwitchHz;
                case 39: return p.keyReleaseLeadSec;
                case 40: return p.idleBoutMedianSec;
                case 41: return p.hurtStrafeFlipProb;
                case 42: return p.hurtCrouchProb;
                case 43: return p.crouchDuty;
                case 44: return p.jumpRatePerMin;
                case 45: return p.slideRatePerMin;
                case 46: return p.sprintShareNoCombat;
                case 47: return p.sprintRunMedianSec;
                case 48: return p.preferredRangeMeters;
                case 49: return p.fightFwdKeepProb;
                case 50: return p.fightFwdKeepProbAds;
                case 51: return p.fightBackProb;
                case 52: return p.lostSightStrafeSec;
                case 53: return p.lostSightAdsHoldMedianSec;
                case 54: return p.lostSightAdsFireFrac;
                case 55: return p.lostSightSettleProb;
                case 56: return p.postKillHoldNoTargetMin;
                case 57: return p.postKillHoldNoTargetMax;
                case 58: return p.spawnLookDelayMean;
                case 59: return p.spawnMoveAfterLookMean;
                case 60: return p.scanInterPanMedianSec;
                case 61: return p.scanRestMedianSec;
                case 62: return p.scanHoldProb;
                case 63: return p.scanMicroAmpMedianDeg;
                case 64: return p.scanPanStepMedianDeg;
                case 65: return p.scanBehindRatePerMin;
                case 66: return p.offCombatPitchDownDeg;
                case 67: return p.offCombatPitchSdDeg;
                case 68: return p.scanThreatBonus;
                case 69: return p.scanOpenWeight;
                case 70: return p.scanTurnCost;
                case 71: return p.scanSprintMaxOffsetDeg;
                case 72: return p.scanSplitDeg;
                case 73: return p.adsRangeMeters;
                case 74: return p.adsCeiling;
                case 75: return p.adsLeadMedianSec;
                case 76: return p.adsMinHoldSec;
                case 77: return p.adsHoldLostSightSec;
                case 79: return p.reloadDrawDelayMedianSec;
                case 80: return p.reloadWhileVisibleProb;
                case 81: return p.emptyReloadDelayMin;
                case 82: return p.emptyReloadDelayMax;
                case 83: return p.grenadeRatePerMin;
                case 84: return p.grenadeFollowupProb;
                case 85: return p.aimLowFarDeg;
                case 86: return p.aimLowSdDeg;
                case 87: return p.headshotProb;
                case 88: return p.scanSameSideBonus;
                default: return 0f;
            }
        }

        private static void Set(HumanBehaviorProfile p, int i, float v)
        {
            switch (i)
            {
                case 0: p.reactMu = v; break;
                case 1: p.reactSigma = v; break;
                case 2: p.reactionFloorSec = v; break;
                case 3: p.unprimedFastPreAimProb = v; break;
                case 4: p.triggerDelayMedianSec = v; break;
                case 5: p.preFireRate = v; break;
                case 6: p.fittsB = v; break;
                case 7: p.fittsA = v; break;
                case 8: p.sigmaAlongFactor = v; break;
                case 9: p.sigmaPerpRatio = v; break;
                case 10: p.overshootRate = v; break;
                case 11: p.flickDualProb = v; break;
                case 12: p.correctiveSubmoveRate = v; break;
                case 13: p.scanPostPanCorrProb = v; break;
                case 14: p.scanMainSeqK = v; break;
                case 15: p.scanMainSeqExp = v; break;
                case 16: p.scanPanPeakVelSigma = v; break;
                case 17: p.stillDeadzoneDeg = v; break;
                case 18: p.stillHoldMedianSec = v; break;
                case 19: p.trackingLagSec = v; break;
                case 20: p.trackingVelMatch = v; break;
                case 21: p.trackingReaimMinSec = v; break;
                case 22: p.trackingReaimMaxSec = v; break;
                case 23: p.holdTremorDeg = v; break;
                case 24: p.holdImpulseRateHz = v; break;
                case 25: p.recoilCompGain = v; break;
                case 26: p.recoilCompGainHip = v; break;
                case 27: p.recoilLagSec = v; break;
                case 28: p.recoilRestBelowDeg = v; break;
                case 29: p.tapDistMid = v; break;
                case 30: p.tapHoldSec = v; break;
                case 31: p.sprayHoldSec = v; break;
                case 32: p.tapGapSec = v; break;
                case 33: p.sprayGapSec = v; break;
                case 34: p.triggerReleaseLagSec = v; break;
                case 35: p.pressLatchTailMedianSec = v; break;
                case 36: p.stopProbFar = v; break;
                case 37: p.stopProbNear = v; break;
                case 38: p.strafeSwitchHz = v; break;
                case 39: p.keyReleaseLeadSec = v; break;
                case 40: p.idleBoutMedianSec = v; break;
                case 41: p.hurtStrafeFlipProb = v; break;
                case 42: p.hurtCrouchProb = v; break;
                case 43: p.crouchDuty = v; break;
                case 44: p.jumpRatePerMin = v; break;
                case 45: p.slideRatePerMin = v; break;
                case 46: p.sprintShareNoCombat = v; break;
                case 47: p.sprintRunMedianSec = v; break;
                case 48: p.preferredRangeMeters = v; break;
                case 49: p.fightFwdKeepProb = v; break;
                case 50: p.fightFwdKeepProbAds = v; break;
                case 51: p.fightBackProb = v; break;
                case 52: p.lostSightStrafeSec = v; break;
                case 53: p.lostSightAdsHoldMedianSec = v; break;
                case 54: p.lostSightAdsFireFrac = v; break;
                case 55: p.lostSightSettleProb = v; break;
                case 56: p.postKillHoldNoTargetMin = v; break;
                case 57: p.postKillHoldNoTargetMax = v; break;
                case 58: p.spawnLookDelayMean = v; break;
                case 59: p.spawnMoveAfterLookMean = v; break;
                case 60: p.scanInterPanMedianSec = v; break;
                case 61: p.scanRestMedianSec = v; break;
                case 62: p.scanHoldProb = v; break;
                case 63: p.scanMicroAmpMedianDeg = v; break;
                case 64: p.scanPanStepMedianDeg = v; break;
                case 65: p.scanBehindRatePerMin = v; break;
                case 66: p.offCombatPitchDownDeg = v; break;
                case 67: p.offCombatPitchSdDeg = v; break;
                case 68: p.scanThreatBonus = v; break;
                case 69: p.scanOpenWeight = v; break;
                case 70: p.scanTurnCost = v; break;
                case 71: p.scanSprintMaxOffsetDeg = v; break;
                case 72: p.scanSplitDeg = v; break;
                case 73: p.adsRangeMeters = v; break;
                case 74: p.adsCeiling = v; break;
                case 75: p.adsLeadMedianSec = v; break;
                case 76: p.adsMinHoldSec = v; break;
                case 77: p.adsHoldLostSightSec = v; break;
                case 79: p.reloadDrawDelayMedianSec = v; break;
                case 80: p.reloadWhileVisibleProb = v; break;
                case 81: p.emptyReloadDelayMin = v; break;
                case 82: p.emptyReloadDelayMax = v; break;
                case 83: p.grenadeRatePerMin = v; break;
                case 84: p.grenadeFollowupProb = v; break;
                case 85: p.aimLowFarDeg = v; break;
                case 86: p.aimLowSdDeg = v; break;
                case 87: p.headshotProb = v; break;
                case 88: p.scanSameSideBonus = v; break;
            }
        }

        private static float[] GetList(HumanBehaviorProfile p, int i)
        {
            switch (i)
            {
                case 78: return p.reloadProbByFill;
                default: return null;
            }
        }

        private static void SetList(HumanBehaviorProfile p, int i, float[] v)
        {
            switch (i)
            {
                case 78: p.reloadProbByFill = v; break;
            }
        }

        /// <summary>What is the same for all people.</summary>
        private static void SetFixed(HumanBehaviorProfile p)
        {
            // ContinuousTier 3: held by BotController.ContinuousTier
            p.heardIsNotSeen = 1f;
            p.fittedPlaystyle = true;
            p.pressModel = true;
            p.stopByRange = true;
            p.scanLook = true;
            p.betaA = 3.95f;
            p.betaB = 2.95f;
            p.tapDistWidth = 14f;
            p.grenadeMaxDistM = 40f;
            p.grenadeFiringScale = 0.33f;
            p.grenadeAfterShotScale = 3.5f;
            p.grenadeLostFreshScale = 2.6f;
            p.grenadeLostScale = 2f;
            p.grenadeSprintScale = 0.15f;
            p.moodSec = 10f;
            p.moodLook = 0.15f;
            p.moodLookSpeed = 0.07f;
            p.moodPitchDeg = 2f;
            p.moodAim = 0.2f;
            p.moodFire = 0.3f;
            p.moodKeys = 0.25f;
            // grenadeStopSec 0.45: needs grenadeStopProb: people stand for half of their throws, the game could only do it for all
        }
    }
}
