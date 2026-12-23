using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.AI
{
    /// <summary>
    /// 12-23 (user: "also recruit needs to be even easier maybe?"): in a match that somebody plays for himself, Recruit and Regular play below their
    /// old levels. The scale of the levels goes on under 0 (the old Recruit) down to -1. Experiments, Turing tests, network matches,
    /// replays, automated runs, AI against AI, matches with an adaptive bot, the player's own team and all levels from Hardened up keep their numbers: nothing in here runs for them.
    /// </summary>
    public static class SoftTier
    {
        /// <summary>The levels that Recruit and Regular play at (they were 0 and 1).</summary>
        public const float Recruit = -0.8f, Regular = 0.15f;
        /// <summary>How many Recruits or Regulars at once go for the player without seeing him.</summary>
        public const int RecruitHunters = 1, RegularHunters = 2;

        /// <summary>A person plays a match of his own on this PC. <paramref name="flag"/> turns it on in a scripted run as well.</summary>
        public static bool OwnMatch(string flag)
        {
            if (LR2RunFlags.HasFlag(flag)) return MatchManager.NetRole == MatchManager.NetMatchRole.Off;
            return !LR2RunFlags.IsAutomatedRun
                && MatchManager.NetRole == MatchManager.NetMatchRole.Off
                && !ExperimentSessionRunner.IsSessionActive
                && !TuringTestRunner.IsSessionActive
                && !ReplayStudio.IsActive
                && !SkirmishSetup.PlayerSpectates
                && !MatchManager.IsAimLabActive;
        }

        /// <summary>
        /// Once per match, after everybody is there. With an adaptive bot in the match all keep their old numbers: the adaptive rule holds the score
        /// then, and a rival Recruit that is easier still takes so much weight from it that the player wins four of five such matches.
        /// </summary>
        public static void Apply(MatchManager match, BotDifficulty[] tiers)
        {
            if (match == null || tiers == null || tiers.Length < 2 || !OwnMatch("-lr2SoftTiers")) return;
            var bots = new System.Collections.Generic.List<BotController>();
            foreach (var c in match.Participants)
            {
                var b = c != null && !c.IsLocalPlayer ? c.GetComponent<BotController>() : null;
                if (b == null) continue;
                if (b.PlaysAdaptive) return;
                bots.Add(b);
            }
            var side = match.LocalPlayer != null ? match.LocalPlayer.Team : TeamId.Alpha;
            foreach (var b in bots) b.PlaySofter(For(b.TierIndex, b.Combatant != null ? b.Combatant.Team : TeamId.None, side), tiers[0], tiers[1]);
        }

        /// <summary>The level a bot of this tier plays at, or NaN when it keeps the old one.</summary>
        public static float For(int tier, TeamId botTeam, TeamId playerTeam)
        {
            if (tier < 0 || tier > 1 || !OwnMatch("-lr2SoftTiers")) return float.NaN;
            if (botTeam != TeamId.None && botTeam == playerTeam) return float.NaN;      // no weaker team mates
            return tier == 0 ? Recruit : Regular;
        }

        /// <summary>The numbers of a level between the old Recruit and the old Regular, or below them.</summary>
        public static BotDifficulty Numbers(float level, BotDifficulty recruit, BotDifficulty regular, string displayName)
        {
            if (recruit == null || regular == null) return null;
            var d = Object.Instantiate(recruit);
            d.hideFlags = HideFlags.HideAndDontSave;
            d.name = displayName + " " + level.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            d.displayName = displayName;
            if (level > 0f) Mix(d, regular, level);
            else Ease(d, -level);
            return d;
        }

        private static BotDifficulty _floor;
        /// <summary>Level -1: sees less to the sides, starts later and wider of the mark, settles slowly, never means the head, does not flank.</summary>
        private static BotDifficulty FloorNumbers
        {
            get
            {
                if (_floor != null) return _floor;
                _floor = ScriptableObject.CreateInstance<BotDifficulty>();
                _floor.hideFlags = HideFlags.HideAndDontSave;
                _floor.reactionTime = new Vector2(0.80f, 1.15f);
                _floor.fieldOfView = 80f;
                _floor.visionRange = 75f;
                _floor.detectionSpeed = 0.50f;
                _floor.hearingMultiplier = 0.75f;
                _floor.aimSpeed = 3.4f;
                _floor.initialAimError = 9.0f;
                _floor.settledAimError = 2.2f;
                _floor.errorDecay = 0.95f;
                _floor.headshotChance = 0f;
                _floor.fireTolerance = 5.4f;
                _floor.aggression = 0.25f;
                _floor.strafeChance = 0.08f;
                _floor.strafeInterval = new Vector2(0.7f, 1.6f);
                _floor.crouchPeekChance = 0.02f;
                _floor.slideChance = 0f;
                _floor.flankChance = 0f;
                _floor.burstSize = new Vector2Int(2, 3);
                _floor.burstPause = new Vector2(0.45f, 0.85f);
                _floor.retreatHealth = 0.38f;
                _floor.useCoverChance = 0.50f;
                _floor.composure = 0f;
                _floor.overshootChance = 0.08f;
                _floor.preFireChance = 0f;
                return _floor;
            }
        }

        /// <summary>Moves the numbers of level 0 toward those of level -1.</summary>
        public static void Ease(BotDifficulty d, float part) => Mix(d, FloorNumbers, part);

        private static void Mix(BotDifficulty d, BotDifficulty to, float k)
        {
            k = Mathf.Clamp01(k);
            d.reactionTime = Vector2.Lerp(d.reactionTime, to.reactionTime, k);
            d.fieldOfView = Mathf.Lerp(d.fieldOfView, to.fieldOfView, k);
            d.visionRange = Mathf.Lerp(d.visionRange, to.visionRange, k);
            d.detectionSpeed = Mathf.Lerp(d.detectionSpeed, to.detectionSpeed, k);
            d.hearingMultiplier = Mathf.Lerp(d.hearingMultiplier, to.hearingMultiplier, k);
            d.aimSpeed = Mathf.Lerp(d.aimSpeed, to.aimSpeed, k);
            d.initialAimError = Mathf.Lerp(d.initialAimError, to.initialAimError, k);
            d.settledAimError = Mathf.Lerp(d.settledAimError, to.settledAimError, k);
            d.errorDecay = Mathf.Lerp(d.errorDecay, to.errorDecay, k);
            d.headshotChance = Mathf.Lerp(d.headshotChance, to.headshotChance, k);
            d.fireTolerance = Mathf.Lerp(d.fireTolerance, to.fireTolerance, k);
            d.aggression = Mathf.Lerp(d.aggression, to.aggression, k);
            d.strafeChance = Mathf.Lerp(d.strafeChance, to.strafeChance, k);
            d.strafeInterval = Vector2.Lerp(d.strafeInterval, to.strafeInterval, k);
            d.crouchPeekChance = Mathf.Lerp(d.crouchPeekChance, to.crouchPeekChance, k);
            d.slideChance = Mathf.Lerp(d.slideChance, to.slideChance, k);
            d.flankChance = Mathf.Lerp(d.flankChance, to.flankChance, k);
            d.burstSize = new Vector2Int(Mathf.RoundToInt(Mathf.Lerp(d.burstSize.x, to.burstSize.x, k)), Mathf.RoundToInt(Mathf.Lerp(d.burstSize.y, to.burstSize.y, k)));
            d.burstPause = Vector2.Lerp(d.burstPause, to.burstPause, k);
            d.retreatHealth = Mathf.Lerp(d.retreatHealth, to.retreatHealth, k);
            d.useCoverChance = Mathf.Lerp(d.useCoverChance, to.useCoverChance, k);
            d.composure = Mathf.Lerp(d.composure, to.composure, k);
            d.overshootChance = Mathf.Lerp(d.overshootChance, to.overshootChance, k);
            d.preFireChance = Mathf.Lerp(d.preFireChance, to.preFireChance, k);
        }

        /// <summary>A curve over the levels 0 to 4 goes on under 0 in the same direction, to at most half and at most one and a half times its
        /// first value, so that a hand gets slower but never stands still.</summary>
        public static float Below(float at0, float at1, float level) =>
            Mathf.Clamp(at0 + (at1 - at0) * level, at0 * 0.5f, at0 * 1.5f);
    }
}
