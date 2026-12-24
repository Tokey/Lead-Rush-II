namespace LR2.Core
{
    /// <summary>
    /// B354 follow-on: the movement rules that change where a soldier is or whether he may fire. Server and client must have the same
    /// ones, so game code asks here and not <see cref="LR2Anim"/>: outside a match the answer is this PC's own switch, in a match it
    /// is the host's (the five fields of NetSettings, copied by NetGame). The parts that move the eye or the gun on the screen for
    /// these rules (BodycamRig) ask here too.
    /// </summary>
    public static class LR2MoveRules
    {
        private static bool s_match, s_slide, s_blocked, s_stairs, s_wall, s_falls;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => s_match = false;

        /// <summary>What a match hosted on this PC starts with: the switches of this run (NetSettings knows nothing of the game).</summary>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HostDefaults()
        {
            LR2.Net.NetSettings.OwnSmoothSlide = LR2Anim.SmoothSlide;
            LR2.Net.NetSettings.OwnBlockedSpeed = LR2Anim.Bumps;
            LR2.Net.NetSettings.OwnStairHold = LR2Anim.Stairs;
            LR2.Net.NetSettings.OwnWallBlock = LR2Anim.WallBlock;
            LR2.Net.NetSettings.OwnFalls = LR2Anim.Falls;
        }

        /// <summary>The slide with an even brake that keeps its speed at the end (<c>-lr2NoSmoothSlide</c>).</summary>
        public static bool SmoothSlide => s_match ? s_slide : LR2Anim.SmoothSlide;
        /// <summary>A soldier who is stopped by something does not go on running on the spot (<c>-lr2NoBumps</c>).</summary>
        public static bool Blocked => s_match ? s_blocked : LR2Anim.Bumps;
        /// <summary>A walking or sliding soldier stays on ramps and stairs on the way down (<c>-lr2NoStairs</c>).</summary>
        public static bool StairHold => s_match ? s_stairs : LR2Anim.Stairs;
        /// <summary>No shot and no sight while the soldier leans on a wall he faces (<c>-lr2NoWallBlock</c>).</summary>
        public static bool WallBlock => s_match ? s_wall : LR2Anim.WallBlock;

        /// <summary>Landings are graded by the height; a heavy one slows him and takes his hands for a moment (<c>-lr2NoFalls</c>).</summary>
        public static bool Falls => s_match ? s_falls : LR2Anim.Falls;

        public static void TakeMatch(bool smoothSlide, bool blocked, bool stairHold, bool wallBlock, bool falls)
        {
            s_match = true;
            s_slide = smoothSlide; s_blocked = blocked; s_stairs = stairHold; s_wall = wallBlock; s_falls = falls;
        }

        public static void LeaveMatch() => s_match = false;
    }
}
