namespace LR2.AI
{
    // 12-22, model claude-opus-5-6. The view and the keys of a fitted bot played from fragments of the player's own recordings (BotController.Fragments.cs, LookFragments.cs,
    // file look_fragments.bin beside this profile). Every default is the old behaviour.
    public partial class HumanBehaviorProfile
    {
        public float fragments = 0f;                  // 0 off; 1 the look while nobody is in view; 2 also the keys of that time; 3 also the keys with an enemy in view
        public float fragWay = 1f;                    // how much the direction of his way counts in the choice
        public float fragAdvance = 6f;                // how closely the chosen fragment keeps the advance of the free draw
        public float fragLost = 1f;                   // the place where an enemy went out of view keeps his look for some seconds
        public float fragWalls = 6f;                  // no way into walls and over edges
        public float fragPace = 0f, fragPaceFight = 0f;   // cost of a short way in the free draw: the player is quicker now than in the older recordings
        public float fragRest = 0f, fragRestFight = 0f;   // cost of standing in the free draw (walls near the way cost the bot movement; this brings the player's own shares back)
        public float fragOnsetSec = 0f, fragOnsetSigma = 1f;   // an enemy comes into view: median until the view turns there (.22; a quarter after more than .5 s); 0 = old rule (.06 to .3 s)
        public bool fragOnsetNext = false;            // also for the next man in view after one has fallen
        public float fragReloadSec = 0f;              // a reload with an enemy in view: the look is the recorded one too, until this long before the end; 0 = the aim stays on the enemy
        public float fragFirstRoundSec = 0.3f;        // ... and from there to the first round at the earliest
        public float fragMinPlaySec = 0.8f;           // a fragment is left for a better one after this time at the earliest
        public int fragTries = 2000;                  // moments looked at for one choice
        public int fragOldFrom = 1000;                // recordings from this number on are older sittings ...
        public float fragOldCost = 0f;                // ... and cost this much more
        public float fragJoin = 1f;                   // how much the speed of the hand at the joint counts: more = fewer jerks and reversals between two fragments
        public float fragSee = 0f, fragSeeNear = 1.6f;    // cost of a fragment that turns his eyes to something nearer than this (m)
        public float fragFlip = 0f;                   // cost of a fragment that begins with the strafe key against the last one held: a joint is no reason to change direction
        public float fragCalm = 0f;                   // cost of a second with a resting hand while nobody is in view
        public float fragFast = 0f;                   // cost of very fast flicks (over 200 deg/s) while nobody is in view
        public float fragIdle = 0f, fragIdleFight = 0f; // cost of standing without a key: less often now than in the older recordings
        public float fragBack = 0f, fragBackFight = 0f; // cost of S keys: the player goes backwards less often now than in the older recordings
        public float fragSights = 0f;                 // cost of a fragment that goes on when his sights go up or down and those of the recording do not
        public float fragStateSights = 1f;            // how much the keys and the speed of the moment count for the next fragment while his sights are up
        public float fragPaceSights = 1f;             // share of fragPaceFight with the sights up
        public bool fragFree = false;                 // his orders name no way for a moment (mostly right after a contact): he goes where the recording goes instead of standing
        public float fragBreakRel = 0f;               // 1: a fragment is left when it fits worse than at its beginning, 0: at a fixed cost
        // 12-23: the view goes to where an enemy can appear (LookPlaces: rays from his eyes and knowledge of the map, file look_places.bin beside this profile, without it walls only).
        // Only with fragments, while nobody is in view. fragOpen 0 = off (no ray, no file); the others count only with it.
        public float fragOpen = 0f;                   // cost of a fragment whose view does not go there
        public float fragOpenFree = 20f;              // no cost up to this error (deg): the eyes go on moving around the place
        public float fragOpenWide = 60f;              // the full cost this much beyond it (deg)
        public float fragOpenNear = 150f;             // places near his way count more: they fall to 1/e this many degrees beside it
        public float fragOpenSpot = 4f;               // weight of the directions in which lines of sight have opened from the square he stands on (map knowledge)
        public float fragOpenKeep = 1.3f;             // the place watched is kept while it is nearly as good as the best one
        // with the sights up the player hardly ever turns fast (99 % of the time under 39 to 67 deg/s while firing, 105 to 159 otherwise; the bots 160 to 330)
        public float sightsMaxTurnDps = 0f;           // soft limit of the view speed (deg/s) with the sights up; 0 = none
        public float fragHome = 0f;                   // every life belongs to one of the player's matches: a fragment from another one (more than one beside it) costs this much more
        public float fragNear = 0f;                   // a fragment from another stretch of the player's matches than the last one costs this much more
        // 12-23, repairs of the engine (model claude-sonnet-5-6); every default is what the engine did before
        public float fragWallNear = 0.35f;            // recorded keys count as walled when the navmesh ends closer than this (m); the navmesh already stands .35 off the walls
        public float fragWallKeep = 0f;               // 1: at a wall the recording's keys keep their pattern (LookWalls) and only the same keys stay replaced; 0: the old rule's direction for .25 s, whatever comes
        public bool fragSpawnKeys = false;            // after a respawn the recording's keys are not held back by spawnMoveAfterLook
        public float fragJoinKeys = 0f;               // s; where two fragments join, the fingers stay until the new recording itself changes a key, at most this long
        public float fragResumeSec = 0f;              // s; walking and fight recordings left less than this ago go on instead of beginning anew (an enemy flickering in and out of view)
        public float fragFightSights = 1f;            // share of fragSights that a running FIGHT fragment pays for the other sights state (the walking one pays all of it)
        public float fragFightWallBreak = 0.6f;       // a fight fragment is left when the walls cost more than this (the walking one: 9)
        public float fragFightBreakAt = 4f;           // a fight fragment is left at once when it fits worse than this
        public float fragFightMinPlay = 0f;           // s; a fight fragment is not left before, unless it ends or a string of fire begins
        public float fragKeyDebounce = 0f;            // s; W A S D change only after the new state has been wanted this long (only with quantizeWasdInput)
        // 12-23, new behaviour: an enemy goes out of sight while the trigger is down: it stays down, aimed where he was. Fire share .5 to 1 s after
        // a loss of sight: the player .09 to .10, the bots of arm f10 .035.
        public float fragLossFireSec = 0f;            // median of that time (s); 0 = the old rules alone
        public float fragLossFireSigma = 0.6f;
    }
}
