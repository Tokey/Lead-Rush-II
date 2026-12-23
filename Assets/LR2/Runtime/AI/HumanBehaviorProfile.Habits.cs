namespace LR2.AI
{
    // 12-22, model claude-opus-5-6. Habits of the player that need a rule and not only a number, measured in the sitting of 12-22 (8 matches) against
    // the fitted bot of the present game (Docs/Research notes of 12-22; the rules are in BotController.Fit.cs). Every default is the old behaviour.
    public partial class HumanBehaviorProfile
    {
        // ---- the look while nobody is in view
        // He looks where his way leads: view against his run direction .5 to .75 s later 27 deg in the sprint and 37 deg in the walk (medians), the bot 38 and 87.
        public float scanAnchorLeadSec = 0f;          // the look turns around the direction to the point of the way he reaches after this time; 0 = the next corner, as before
        public float scanWalkFollow = 0f;             // share of a bend of the way that a walking look follows (the sprint has scanSprintSteerGain)
        // In a sprint he turns a corner in one slow, long movement (45 to 90 deg: .55 s, peak 227 deg/s, 19 a minute); the bot sent steps of 2.5 to 14 deg (54 small moves a
        // minute, he 31) or a quick pan (.35 s, 307 deg/s).
        public float scanSteerGlide = 0f;             // the view takes up a bend of the way in one movement: rate of the spring (1/s), begins at scanSteerStepMinDeg..MaxDeg owed; 0 = steps, as before
        public float scanMicroProb = 1f;              // chance that a rest of the hand ends in a small movement; otherwise the hand rests on (his hand rests .28 of the time, the bot's .12)
        public float scanNoiseFreshSec = 2f;          // a noise counts as a fresh threat for the look this long; he does not whip round to a shot, he gets there along his way within 2 to 3 s
        public float[] scanPitchBySight = new float[0];   // degrees down by the free sight in that direction: under 8 m, 8 to 15 m, beyond (his 5.7, 4.4, 1.3); empty = old
        public float scanFloorProb = 0f, scanFloorM = 12f;   // chance that a turn ends on the floor this far ahead (he .27 of the time, the bot .14)

        public float panPointed = 0f;                 // turns over 45 deg: speed x duration / size 2.15 against the bot's 1.73; his turns start and end slower around the same peak (.25)

        // ---- sights
        // He turns from the hip: 4.7 moves over 60 deg/s a minute with the sights up, the bot 44.
        public float adsTurnMaxDeg = 0f;              // sights up and the next aim further off than this: sights down first, then the turn; 0 = old
        public float adsRaiseErrMedianDeg = 0f, adsRaiseErrSigma = 0.8f;   // the sights go up once the view is this near (log-normal, drawn for every raise); 0 = old
        public float adsRaiseMaxRateDps = 30f;        // ... and slower than this
        public float adsRaiseAfterViewSec = 0.28f;    // ... and the enemy has been in view this long
        public float adsRaiseLeadSec = 0.07f;         // from the sights to the first round (log-normal median)
        public float adsHipStartProb = 0.15f;         // share of the presses that start from the hip, the sights come up under fire
        public bool lostSightHoldAlways = false;      // the hold of the view after a loss (lostSightAdsHoldMedianSec) also when he did not fire, as long as the sights are up

        // ---- an enemy comes into view
        // .1 to .35 s after a contact the bot's view stood still (median 1 to 2 deg/s, he 26 to 35) and then whipped round; his hand goes on until he has noticed the enemy.
        public float contactLookGoesOn = 0f;          // 1: the look on the way goes on through the reaction time; 0 = the view stops
        public float scanAfterShotSec = 0.4f;            // the look around waits so long after his own last round (0.4 = as before; he looks on after .1 to .2 s)
        public float afterStringLookProb = 0f, afterStringLookSec = 0.7f;   // after a string the look goes on for a moment although the enemy is still in view (after a tap half as often); 0 = he stares at him.
                                                                         // Counted for the SAME enemy still in line the player does this after 1 string in 9 (53 strings), so more than .1 is wrong
        public float contactLateProb = 0f, contactLateSec = 0.55f;   // some enemies are noticed late (he turns to 10 to 20 % of them after more than .5 s); never under fire or within 8 m
        public bool nextEnemyRestAlways = false;      // postKillNextMedianSec also when the last one got out of view: he is 13 deg off the next one after .3 s and 17 to 23 after .8 s, the bot 4 and 8
        public float reloadLookAsideProb = 0f, reloadLookAsideDeg = 20f;   // while he reloads he turns away from the enemy (7 to 26 deg off, the bot 2 to 5); back after 1.1 s

        // ---- turns to an enemy, press
        public float flickPartMinDeg = 0f;            // a turn to an enemy of more than this is done in parts; 0 = in one
        public float flickPartMinFrac = 0.55f, flickPartMaxFrac = 0.85f;   // the share of the way of the first part
        public float pressMaxTurnDps = 0f;            // no new press while the view turns faster than this (he presses at 5 deg/s, p90 24; the bot in the middle of the turn); 0 = old
        public float[] contactTriggerSec = new float[0];  // no round before this time after an enemy has come into view, medians under 12 m, 12 to 20, 20 to 30, beyond; empty = old
        public float contactTriggerSigma = 0.4f;

        // ---- the hand while firing
        public float sprayReaimSec = 0f;              // in a string the hand looks for the target anew this often (his hand turns 1.9 times a second); 0 = every trackingReaim
        public float sprayTremorScale = 1f;
        public float sprayWeaveDps = 2.4f;
        // Replayed on his 53 strings of the sitting (build/sim_spray.py): hand under 5 deg/s in .36 of the time (old rule .13, this one .33), never up, pull by round as his.
        public float recoilPullShare = 0f;            // the pull as a share of the climb of the view a round (his: 1.03 from the third round on); 0 = old model
        public float recoilPullRampSec = 0.1f;        // full pull this long after the first round
        public float sprayStrokeSec = 0.15f, sprayRestSec = 0.05f, sprayStrokeSpread = 0.8f;   // his hand works in strokes and rests between them (medians), each with its own strength
        public float sprayHeightGain = 0.35f;         // more pull for every degree the view is above the target, less below it (his view stands .85 deg above from the first round on)
        public float mouseCountDeg = 0f;              // the view turns in whole counts of a mouse (his: .07 deg from the hip, .042 with the sights up); 0 = without steps
        public float trackVelMatchSd = 0f;            // spread of how well the hand meets the speed of a moving target from one look to the next (he is ahead of it in .25 of the time, the bot in .08)

        // ---- after a kill, after a loss
        // From the kill: he fires on for 4 rounds (last one after .37 to .42 s, p10 to p90 .21 to .72; no round in 4 to 7 %), and with the trigger up he turns away at once
        // (10 deg after .2 s, 20 to 24 after .4 s). The bot: .28 s, no round in 17 %, then a stare of 1 s at the place.
        public float postKillFireMedianSec = 0f, postKillFireSigma = 0.3f;   // the trigger stays down this long after the kill; 0 = old (.09 to .22 s, 3 rounds)
        public float scanAfterLossSec = 0f;           // an enemy gets out of view: the look around begins not before this median after it (the player is 15 deg away after .8 s; the bot .05 to .4 s and 30 deg)
        public float postKillNextMedianSec = 0f, postKillNextSigma = 0.25f;   // rest before the turn to the next enemy in view (he .55 s, the bot .28); 0 = old
        public bool lostSightFiringOnly = false;      // the settle of lostSightSettleProb only when he was firing (a runner runs on)

        // ---- keys: fingers instead of a stick
        // W goes down 17 times a minute (bot 34) and stays 1.4 s while roaming (.6); between A and D the axis rests .08 s in a fight and .18 s elsewhere (0 in the bot).
        public float fingers = 0f;                    // 1: W, S and A/D are pressed by fingers with these times
        public float keyMinPressSec = 0.12f;
        public float keyForwardHoldSec = 1.35f, keyForwardHoldViewSec = 1.05f, keyForwardHoldSigma = 0.95f;   // drawn; a fight's end cuts them to his .77
        public float keyForwardOverrunSec = 0.6f;     // W stays at most this long after the way has turned to the side
        public float keySideHoldSec = 0.6f, keySideHoldRoamSec = 0.35f, keySideHoldSigma = 0.8f;
        public float keySideRestViewSec = 0.077f, keySideRestRoamSec = 0.178f, keySideRestSigma = 1.2f;
        public float keyBackHoldSec = 0.5f;
        public float keyIdleSec = 0.06f;              // longest time without any key while the way goes on (median)
        // The keys of a fight are his, not the way's: W .46 of the time from the hip and .15 with the sights up or firing, standing .14 and .31 (bot .27/.04, .30 and .48).
        public float fightFeet = 0f;                  // 1: with an enemy in view the fingers walk by these shares (needs fingers)
        public float fightForwardShare = 0.42f, fightForwardShareAimed = 0.13f;
        public float fightSideChangeProb = 0.55f;      // the next side key is the other one
        public float fightSideGapSec = 0.17f, fightSideGapSightsSec = 0.75f;   // the gap before the same one again, from the hip and with the sights up
        public float fightBackPerMin = 4f;
        public float sprintSightTailMedianSec = 0f, sprintSightTailSigma = 0.75f;   // a sprint goes on this long after an enemy has come into view (he .35 s); 0 = old

        // ---- trigger, reload, grenades
        public float emptyHoldMedianSec = 0f, emptyHoldSigma = 1f;   // the finger stays on the trigger of an empty magazine (he .21 to .31 s); the gun reloads by itself then; 0 = old
        public float grenadeStopProb = 1f;            // share of the throws with a stand (grenadeStopSec); he .56
        public float grenadeArc = 0f;                 // 1: the view goes up by the range before a throw and is not lowered to the floor
    }
}
