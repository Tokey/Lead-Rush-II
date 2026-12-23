// Written by Tools/llm_people_table.py from Data/LlmPeople/people.json (version 2, 2026-12-22, claude-opus-5-6). Do not edit by hand.
// 89 knobs of a person. Not in the game (rules that did not pass their bench): keyForwardHoldSec, keyForwardHoldViewSec, keyForwardOverrunSec, keySideHoldRoamSec, keySideHoldSec, keySideRestRoamSec, keySideRestViewSec, keyBackHoldSec, keyMinPressSec, fightForwardShare, fightForwardShareAimed, fightSideChangeProb, fightSideGapSec, fightSideGapSightsSec, fightBackPerMin, sprintSightTailMedianSec, scanAnchorLeadSec, scanWalkFollow, scanMicroProb, scanPitchBySight, scanFloorProb, mouseCountDeg, adsTurnMaxDeg, adsRaiseErrMedianDeg, adsRaiseAfterViewSec, adsRaiseLeadSec, adsHipStartProb, pressMaxTurnDps, contactTriggerSec, recoilPullShare, recoilPullRampSec, sprayStrokeSpread, trackVelMatchSd, postKillNextMedianSec, emptyHoldMedianSec, grenadeStopProb, contactLateProb, reloadLookAsideProb, sprayReaimSec, scanSteerGlide.
namespace LR2.AI.LLM
{
    public static partial class HumanPopulation
    {
        public const string Table = "people.json 2026-12-22, version 2";
        public static readonly string[] TraitNames = { "skill", "hand", "view", "keys", "haste", "drive", "steady", "nades" };

        // name, scale, middle, shift against the fitted profile (NaN = the middle always holds), without a fitted value: 1 = take the middle, 0 = leave it off,
        // spread between people, lowest, highest, follows the draw of, own part, loads of the traits
        internal static readonly Knob[] Knobs =
        {
            new Knob("reactMu", Scale.Add, -0.664f, -0.084f, 1, 0.21f, -1.08f, -0.25f, -1, 0.89f, -0.22f, 0f, 0f, 0f, -0.15f, -0.37f, 0f, 0f),
            new Knob("reactSigma", Scale.Log, 0.44f, 0f, 1, 0.235f, 0.26f, 0.7f, -1, 0.436f, 0f, 0f, 0f, 0f, 0f, 0f, -0.9f, 0f),
            new Knob("reactionFloorSec", Scale.Log, 0.2f, float.NaN, 1, 0.115f, 0.16f, 0.26f, -1, 0.89f, -0.22f, 0f, 0f, 0f, -0.15f, -0.37f, 0f, 0f),
            new Knob("unprimedFastPreAimProb", Scale.Logit, 0.03f, float.NaN, 1, 0.47f, 0.005f, 0.08f, -1, 0.954f, 0f, 0f, 0f, 0f, 0.3f, 0f, 0f, 0f),
            new Knob("triggerDelayMedianSec", Scale.Log, 0.018f, 0f, 1, 0.38f, 0.008f, 0.05f, -1, 0.866f, 0f, 0f, 0f, 0f, -0.5f, 0f, 0f, 0f),
            new Knob("preFireRate", Scale.Logit, 0.45f, 0f, 1, 0.34f, 0.2f, 0.75f, -1, 0.866f, 0f, 0f, 0f, 0f, 0.5f, 0f, 0f, 0f),
            new Knob("fittsB", Scale.Log, 0.05208f, 0.0816f, 1, 0.167f, 0.036f, 0.076f, -1, 0.357f, -0.25f, -0.9f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("fittsA", Scale.Log, 0.0651f, 0.0816f, 1, 0.167f, 0.045f, 0.095f, 6, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("sigmaAlongFactor", Scale.Log, 0.08191f, -0.1483f, 1, 0.2f, 0.05f, 0.13f, -1, 0.869f, -0.35f, 0f, 0f, 0f, 0.35f, 0f, 0f, 0f),
            new Knob("sigmaPerpRatio", Scale.Log, 0.3f, float.NaN, 1, 0.25f, 0.18f, 0.5f, -1, 0.98f, -0.2f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("overshootRate", Scale.Logit, 0.8f, 0f, 1, 0.5f, 0.55f, 0.93f, -1, 0.917f, 0f, 0f, 0f, 0f, 0.4f, 0f, 0f, 0f),
            new Knob("flickDualProb", Scale.Logit, 0.3892f, -0.25f, 1, 0.4f, 0.18f, 0.7f, -1, 0.51f, 0f, 0f, 0.86f, 0f, 0f, 0f, 0f, 0f),
            new Knob("correctiveSubmoveRate", Scale.Logit, 0.87f, float.NaN, 1, 0.6f, 0.6f, 0.98f, -1, 0.866f, 0f, 0f, 0.5f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanPostPanCorrProb", Scale.Logit, 0.43782f, -0.25f, 1, 0.4f, 0.2f, 0.75f, 11, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanMainSeqK", Scale.Log, 16.98913f, -0.0578f, 1, 0.19f, 11.6f, 24.9f, -1, 0.343f, 0.3f, 0.89f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanMainSeqExp", Scale.Add, 0.78f, 0f, 1, 0.066f, 0.65f, 0.91f, -1, 0.714f, 0f, 0.7f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanPanPeakVelSigma", Scale.Log, 0.4185f, -0.0726f, 1, 0.14f, 0.31f, 0.56f, -1, 0.8f, 0f, 0f, 0f, 0f, 0f, 0f, -0.6f, 0f),
            new Knob("stillDeadzoneDeg", Scale.Log, 1.2f, 0f, 1, 0.17f, 0.85f, 1.7f, -1, 0.8f, 0f, 0f, -0.6f, 0f, 0f, 0f, 0f, 0f),
            new Knob("stillHoldMedianSec", Scale.Log, 0.2554f, 0.0622f, 1, 0.167f, 0.18f, 0.36f, -1, 0.51f, 0f, 0f, -0.86f, 0f, 0f, 0f, 0f, 0f),
            new Knob("trackingLagSec", Scale.Log, 0.1f, 0f, 1, 0.13f, 0.065f, 0.17f, -1, 0.887f, -0.35f, -0.3f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("trackingVelMatch", Scale.Add, 0.66871f, -0.0313f, 1, 0.08f, 0.52f, 0.85f, -1, 0.893f, 0.45f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("trackingReaimMinSec", Scale.Log, 0.1f, 0f, 1, 0.17f, 0.07f, 0.145f, 19, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("trackingReaimMaxSec", Scale.Log, 0.18f, 0f, 1, 0.17f, 0.13f, 0.26f, 19, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("holdTremorDeg", Scale.Log, 0.052f, 0f, 1, 0.23f, 0.033f, 0.085f, -1, 0.894f, -0.2f, 0f, 0f, 0f, 0f, 0f, -0.4f, 0f),
            new Knob("holdImpulseRateHz", Scale.Log, 5.2f, 0f, 1, 0.15f, 3.9f, 7f, -1, 0.866f, 0f, 0f, 0.5f, 0f, 0f, 0f, 0f, 0f),
            new Knob("recoilCompGain", Scale.Add, 0.929f, -0.091f, 1, 0.126f, 0.66f, 1.15f, -1, 0.906f, 0.3f, 0f, 0f, 0f, -0.3f, 0f, 0f, 0f),
            new Knob("recoilCompGainHip", Scale.Add, 0.835f, -0.085f, 1, 0.126f, 0.55f, 1.1f, 25, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("recoilLagSec", Scale.Log, 0.115f, 0f, 1, 0.175f, 0.08f, 0.165f, -1, 0.954f, -0.3f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("recoilRestBelowDeg", Scale.Add, 0.7f, 0f, 1, 0.25f, 0.2f, 1.2f, -1, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("tapDistMid", Scale.Add, 21.336f, -3.164f, 1, 12.502f, 3f, 46f, -1, 0.937f, 0f, 0f, 0f, 0f, -0.35f, 0f, 0f, 0f),
            new Knob("tapHoldSec", Scale.Log, 0.10059f, -0.1251f, 1, 0.207f, 0.066f, 0.155f, -1, 0.98f, 0f, 0f, 0f, 0f, -0.2f, 0f, 0f, 0f),
            new Knob("sprayHoldSec", Scale.Log, 1.17675f, -0.0604f, 1, 0.186f, 0.8f, 1.72f, -1, 0.893f, 0f, 0f, 0f, 0f, 0.45f, 0f, 0f, 0f),
            new Knob("tapGapSec", Scale.Log, 0.05083f, 0.1218f, 1, 0.403f, 0.023f, 0.12f, -1, 0.954f, 0f, 0f, 0f, 0f, -0.3f, 0f, 0f, 0f),
            new Knob("sprayGapSec", Scale.Log, 0.10716f, 0.0692f, 1, 0.199f, 0.07f, 0.165f, -1, 0.954f, 0f, 0f, 0f, 0f, -0.3f, 0f, 0f, 0f),
            new Knob("triggerReleaseLagSec", Scale.Log, 0.26f, 0f, 1, 0.175f, 0.18f, 0.38f, -1, 0.933f, -0.2f, 0f, 0f, 0f, 0f, -0.3f, 0f, 0f),
            new Knob("pressLatchTailMedianSec", Scale.Log, 0.45f, 0f, 0, 0.186f, 0.31f, 0.66f, -1, 0.893f, 0f, 0f, 0f, 0f, 0.45f, 0f, 0f, 0f),
            new Knob("stopProbFar", Scale.Logit, 0.41399f, 0.142f, 1, 0.337f, 0.22f, 0.68f, -1, 0.894f, 0.2f, 0f, 0f, 0f, -0.4f, 0f, 0f, 0f),
            new Knob("stopProbNear", Scale.Logit, 0.03442f, 0.142f, 1, 0.337f, 0.015f, 0.08f, 36, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("strafeSwitchHz", Scale.Log, 0.34223f, 0.2748f, 1, 0.393f, 0.16f, 0.76f, -1, 0.626f, 0f, 0f, 0f, 0.78f, 0f, 0f, 0f, 0f),
            new Knob("keyReleaseLeadSec", Scale.Log, 0.16f, 0f, 1, 0.2f, 0.1f, 0.25f, -1, 0.954f, 0f, 0f, 0f, 0f, 0f, -0.3f, 0f, 0f),
            new Knob("idleBoutMedianSec", Scale.Log, 0.56387f, -0.1266f, 1, 0.161f, 0.4f, 0.8f, -1, 0.893f, 0f, 0f, 0f, -0.45f, 0f, 0f, 0f, 0f),
            new Knob("hurtStrafeFlipProb", Scale.Logit, 0.08f, float.NaN, 1, 0.5f, 0.03f, 0.2f, -1, 0.917f, 0f, 0f, 0f, 0.4f, 0f, 0f, 0f, 0f),
            new Knob("hurtCrouchProb", Scale.Logit, 0.03f, float.NaN, 1, 0.62f, 0.005f, 0.12f, -1, 0.925f, 0f, 0f, 0f, 0f, 0.38f, 0f, 0f, 0f),
            new Knob("crouchDuty", Scale.Log, 0.005f, float.NaN, 1, 0.62f, 0.0015f, 0.018f, -1, 0.925f, 0f, 0f, 0f, 0f, 0.38f, 0f, 0f, 0f),
            new Knob("jumpRatePerMin", Scale.Log, 0.18f, float.NaN, 1, 0.69f, 0.04f, 0.8f, -1, 0.827f, 0f, 0f, 0.35f, 0.44f, 0f, 0f, 0f, 0f),
            new Knob("slideRatePerMin", Scale.Log, 0.1f, float.NaN, 1, 0.9f, 0.015f, 0.6f, -1, 0.906f, 0f, 0f, 0f, 0.3f, 0f, 0.3f, 0f, 0f),
            new Knob("sprintShareNoCombat", Scale.Logit, 0.9f, 0f, 1, 0.37f, 0.8f, 0.96f, -1, 0.8f, 0f, 0f, 0f, 0f, 0f, 0.6f, 0f, 0f),
            new Knob("sprintRunMedianSec", Scale.Log, 0.6f, 0f, 0, 0.25f, 0.36f, 0.99f, -1, 0.906f, 0f, 0f, 0f, -0.3f, 0f, 0.3f, 0f, 0f),
            new Knob("preferredRangeMeters", Scale.Log, 24f, 0f, 1, 0.19f, 16.5f, 35f, -1, 0.866f, 0f, 0f, 0f, 0f, 0f, -0.5f, 0f, 0f),
            new Knob("fightFwdKeepProb", Scale.Logit, 0.5f, 0f, 1, 0.36f, 0.3f, 0.7f, -1, 0.866f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f, 0f),
            new Knob("fightFwdKeepProbAds", Scale.Logit, 0.2f, 0f, 1, 0.36f, 0.1f, 0.35f, 49, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("fightBackProb", Scale.Logit, 0.1f, 0f, 1, 0.38f, 0.045f, 0.2f, -1, 0.917f, 0f, 0f, 0f, 0f, 0f, -0.4f, 0f, 0f),
            new Knob("lostSightStrafeSec", Scale.Log, 2f, 0f, 1, 0.4f, 0.9f, 4.4f, -1, 0.954f, 0f, 0f, 0f, 0f, 0f, -0.3f, 0f, 0f),
            new Knob("lostSightAdsHoldMedianSec", Scale.Log, 0.93f, 0.103f, 1, 0.398f, 0.21f, 2.05f, -1, 0.933f, 0f, 0f, 0f, 0f, 0f, -0.3f, 0.2f, 0f),
            new Knob("lostSightAdsFireFrac", Scale.Logit, 0.4f, float.NaN, 1, 0.5f, 0.15f, 0.7f, -1, 0.893f, 0f, 0f, 0f, 0f, 0.45f, 0f, 0f, 0f),
            new Knob("lostSightSettleProb", Scale.Logit, 0.35f, 0f, 1, 0.36f, 0.15f, 0.6f, -1, 0.866f, 0f, 0f, 0f, 0f, 0f, -0.5f, 0f, 0f),
            new Knob("postKillHoldNoTargetMin", Scale.Log, 0.22f, float.NaN, 1, 0.25f, 0.13f, 0.38f, -1, 0.959f, 0f, 0f, -0.2f, 0f, 0f, -0.2f, 0f, 0f),
            new Knob("postKillHoldNoTargetMax", Scale.Log, 1.05f, float.NaN, 1, 0.25f, 0.6f, 1.8f, 56, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("spawnLookDelayMean", Scale.Log, 0.4f, 0f, 1, 0.175f, 0.28f, 0.57f, -1, 0.954f, 0f, 0f, 0f, 0f, 0f, -0.3f, 0f, 0f),
            new Knob("spawnMoveAfterLookMean", Scale.Log, 0.27f, 0f, 1, 0.25f, 0.16f, 0.45f, -1, 0.917f, 0f, 0f, 0f, 0f, 0f, -0.4f, 0f, 0f),
            new Knob("scanInterPanMedianSec", Scale.Log, 0.54f, 0.077f, 1, 0.242f, 0.33f, 0.88f, -1, 0.76f, 0f, -0.25f, -0.6f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanRestMedianSec", Scale.Log, 0.08513f, 0.0622f, 1, 0.18f, 0.059f, 0.12f, -1, 0.51f, 0f, 0f, -0.86f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanHoldProb", Scale.Logit, 0.1f, 0f, 1, 0.306f, 0.055f, 0.18f, 61, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanMicroAmpMedianDeg", Scale.Log, 2.7f, 0f, 1, 0.12f, 2.1f, 3.45f, -1, 0.954f, 0f, 0f, 0f, 0f, 0f, -0.3f, 0f, 0f),
            new Knob("scanPanStepMedianDeg", Scale.Log, 35.36884f, -0.0177f, 1, 0.121f, 27.8f, 45f, -1, 0.888f, 0f, 0f, 0f, 0f, 0f, -0.46f, 0f, 0f),
            new Knob("scanBehindRatePerMin", Scale.Log, 4.5f, float.NaN, 1, 0.45f, 1.8f, 11f, -1, 0.915f, 0.2f, 0f, 0.35f, 0f, 0f, 0f, 0f, 0f),
            new Knob("offCombatPitchDownDeg", Scale.Add, 4.75f, -1.25f, 1, 1.6f, 1.5f, 8f, -1, 0.963f, 0f, 0f, 0.27f, 0f, 0f, 0f, 0f, 0f),
            new Knob("offCombatPitchSdDeg", Scale.Log, 3.48f, 0.1823f, 1, 0.245f, 2.1f, 5.7f, -1, 0.917f, 0f, 0f, 0.4f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanThreatBonus", Scale.Add, 1.2f, 0f, 1, 0.3f, 0.6f, 1.8f, -1, 0.915f, 0.35f, 0f, 0f, 0f, 0f, 0.2f, 0f, 0f),
            new Knob("scanOpenWeight", Scale.Log, 0.7f, 0f, 1, 0.25f, 0.43f, 1.15f, -1, 0.98f, 0.2f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanTurnCost", Scale.Log, 1f, 0f, 1, 0.25f, 0.6f, 1.65f, -1, 0.954f, 0f, 0f, -0.3f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanSprintMaxOffsetDeg", Scale.Log, 60f, 0f, 1, 0.25f, 36f, 95f, -1, 0.98f, 0f, 0f, 0.2f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanSplitDeg", Scale.Log, 100f, 0f, 1, 0.35f, 55f, 190f, -1, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("adsRangeMeters", Scale.Log, 9.5f, 0f, 1, 0.35f, 5f, 18f, -1, 0.915f, 0f, 0f, 0f, 0f, -0.35f, -0.2f, 0f, 0f),
            new Knob("adsCeiling", Scale.Logit, 0.97f, 0f, 1, 0.6f, 0.85f, 0.99f, 73, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("adsLeadMedianSec", Scale.Log, 0.08f, 0f, 1, 0.3f, 0.045f, 0.15f, -1, 0.98f, -0.2f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("adsMinHoldSec", Scale.Log, 0.45f, 0f, 1, 0.25f, 0.28f, 0.75f, -1, 0.98f, 0f, 0f, 0f, 0f, -0.2f, 0f, 0f, 0f),
            new Knob("adsHoldLostSightSec", Scale.Log, 0.35f, 0f, 1, 0.398f, 0.16f, 0.8f, 53, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("reloadProbByFill", Scale.LogitList, 0f, -0.3482f, 0, 0.737f, -1.5f, 1.5f, -1, 0.933f, 0f, 0f, 0.3f, 0f, 0.2f, 0f, 0f, 0f),
            new Knob("reloadDrawDelayMedianSec", Scale.Log, 0.38277f, 0.1791f, 1, 0.244f, 0.23f, 0.62f, -1, 0.98f, 0f, 0f, 0f, 0f, 0f, -0.2f, 0f, 0f),
            new Knob("reloadWhileVisibleProb", Scale.Logit, 0.15f, 0f, 1, 0.44f, 0.06f, 0.32f, -1, 0.921f, -0.25f, 0f, 0f, 0f, 0.3f, 0f, 0f, 0f),
            new Knob("emptyReloadDelayMin", Scale.Log, 0.1f, 0f, 1, 0.244f, 0.06f, 0.17f, 79, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("emptyReloadDelayMax", Scale.Log, 0.32f, 0f, 1, 0.244f, 0.2f, 0.55f, 79, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("grenadeRatePerMin", Scale.Log, 4.30415f, -0.4045f, 1, 0.78f, 0.9f, 9f, -1, 0.384f, 0.2f, 0f, 0f, 0f, 0.3f, 0f, 0f, 0.85f),
            new Knob("grenadeFollowupProb", Scale.Logit, 0.45f, 0f, 1, 0.5f, 0.2f, 0.7f, -1, 0.866f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f),
            new Knob("aimLowFarDeg", Scale.Add, 0.7f, float.NaN, 1, 0.35f, 0.05f, 1.35f, -1, 0.968f, -0.25f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("aimLowSdDeg", Scale.Log, 0.38f, 0f, 1, 0.2f, 0.26f, 0.56f, 8, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("headshotProb", Scale.Logit, 0.056f, 0.1197f, 1, 0.42f, 0.03f, 0.15f, -1, 0.968f, 0.25f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("scanSameSideBonus", Scale.Add, 0.59476f, 0.1448f, 1, 0.256f, 0.05f, 1.15f, -1, 0.822f, 0f, 0.33f, -0.25f, -0.3f, 0f, 0.25f, 0f, 0f),
        };

        // the numbers of his head (LlmPerson); Percentile: the place among all people, 0 to 1
        internal static readonly Knob[] MindKnobs =
        {
            new Knob("skill", Scale.Percentile, 0.5f, float.NaN, 1, 1f, 0f, 1f, -1, 0f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("courage", Scale.Percentile, 0.5f, float.NaN, 1, 1f, 0f, 1f, -1, 0.52f, 0f, 0f, 0f, 0f, 0.3f, 0.8f, 0f, 0f),
            new Knob("patience", Scale.Percentile, 0.5f, float.NaN, 1, 1f, 0f, 1f, -1, 0.775f, 0f, 0f, -0.2f, 0f, 0f, -0.6f, 0f, 0f),
            new Knob("awareness", Scale.Percentile, 0.5f, float.NaN, 1, 1f, 0f, 1f, -1, 0.917f, 0.4f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("calm", Scale.Percentile, 0.5f, float.NaN, 1, 1f, 0f, 1f, -1, 0.742f, 0f, 0f, 0f, 0f, -0.3f, 0f, 0.6f, 0f),
            new Knob("roaming", Scale.Percentile, 0.5f, float.NaN, 1, 1f, 0f, 1f, -1, 0.8f, 0f, 0f, 0f, 0f, 0f, 0.6f, 0f, 0f),
            new Knob("company", Scale.Percentile, 0.5f, float.NaN, 1, 1f, 0f, 1f, -1, 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("grenades", Scale.Percentile, 0.5f, float.NaN, 1, 1f, 0f, 1f, 83, 0.384f, 0.2f, 0f, 0f, 0f, 0.3f, 0f, 0f, 0.85f),
            new Knob("consistency", Scale.Percentile, 0.5f, float.NaN, 1, 1f, 0f, 1f, -1, 0.6f, 0f, 0f, 0f, 0f, 0f, 0f, 0.8f, 0f),
            new Knob("decideSec", Scale.Log, 0.54f, float.NaN, 1, 0.175f, 0.36f, 0.85f, -1, 0.872f, -0.25f, 0f, 0f, 0f, -0.2f, -0.37f, 0f, 0f),
            new Knob("decideSigma", Scale.Log, 0.31f, float.NaN, 1, 0.235f, 0.2f, 0.48f, -1, 0.436f, 0f, 0f, 0f, 0f, 0f, 0f, -0.9f, 0f),
            new Knob("hurtAt", Scale.Add, 0.38f, float.NaN, 1, 0.09f, 0.15f, 0.62f, -1, 0.917f, 0f, 0f, 0f, 0f, 0f, -0.4f, 0f, 0f),
            new Knob("lowAmmoAt", Scale.Log, 0.28f, float.NaN, 1, 0.3f, 0.12f, 0.5f, -1, 0.933f, 0f, 0f, 0.3f, 0f, 0.2f, 0f, 0f, 0f),
            new Knob("nearM", Scale.Log, 9f, float.NaN, 1, 0.19f, 6f, 13f, -1, 0.954f, 0f, 0f, 0f, 0f, 0f, 0.3f, 0f, 0f),
            new Knob("farM", Scale.Log, 26f, float.NaN, 1, 0.19f, 18f, 38f, -1, 0.954f, 0f, 0f, 0f, 0f, 0f, -0.3f, 0f, 0f),
            new Knob("staySec", Scale.Log, 6f, float.NaN, 1, 0.35f, 1.5f, 16f, -1, 0.829f, 0f, 0f, -0.1f, 0f, 0f, -0.55f, 0f, 0f),
            new Knob("chaseSec", Scale.Log, 3.5f, float.NaN, 1, 0.4f, 1.2f, 9f, -1, 0.8f, 0f, 0f, 0f, 0f, 0f, 0.6f, 0f, 0f),
            new Knob("quietSec", Scale.Log, 18f, float.NaN, 1, 0.35f, 7f, 45f, -1, 0.866f, 0f, 0f, 0f, 0f, 0f, -0.5f, 0f, 0f),
            new Knob("grenadesPerMin", Scale.Log, 3.91f, float.NaN, 1, 0.78f, 0.3f, 8f, 83, 0.384f, 0.2f, 0f, 0f, 0f, 0.3f, 0f, 0f, 0.85f),
            new Knob("directionErrorDeg", Scale.Log, 19f, float.NaN, 1, 0.22f, 9f, 35f, -1, 0.98f, -0.2f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
            new Knob("distanceErrorSigma", Scale.Log, 0.45f, float.NaN, 1, 0.4f, 0.18f, 0.85f, -1, 0.98f, -0.2f, 0f, 0f, 0f, 0f, 0f, 0f, 0f),
        };

        private static void SetMind(LlmPerson p, int i, float v)
        {
            switch (i)
            {
                case 0: p.skill = v; break;
                case 1: p.courage = v; break;
                case 2: p.patience = v; break;
                case 3: p.awareness = v; break;
                case 4: p.calm = v; break;
                case 5: p.roaming = v; break;
                case 6: p.company = v; break;
                case 7: p.grenades = v; break;
                case 8: p.consistency = v; break;
                case 9: p.decideSec = v; break;
                case 10: p.decideSigma = v; break;
                case 11: p.hurtAt = v; break;
                case 12: p.lowAmmoAt = v; break;
                case 13: p.nearM = v; break;
                case 14: p.farM = v; break;
                case 15: p.staySec = v; break;
                case 16: p.chaseSec = v; break;
                case 17: p.quietSec = v; break;
                case 18: p.grenadesPerMin = v; break;
                case 19: p.directionErrorDeg = v; break;
                case 20: p.distanceErrorSigma = v; break;
            }
        }
    }
}
