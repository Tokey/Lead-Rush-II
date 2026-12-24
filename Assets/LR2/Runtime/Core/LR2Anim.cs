namespace LR2.Core
{
    /// <summary>
    /// B354: the switches of the new body animation. Like the body springs (LR2BodyMotion) it is on in live play and off in
    /// scripted runs, so old bench numbers stay comparable; <c>-lr2BodyAnim</c> turns it on there and <c>-lr2NoBodyAnim</c>
    /// turns it off everywhere. One more switch for each part, to compare: <c>-lr2RawBob</c> (camera beat), <c>-lr2NoLegs</c>
    /// (captured leg motion), <c>-lr2NoGunWeight</c> (inertia of the gun at the hip), <c>-lr2NoReloadReturn</c> (the timing of the
    /// tactical reload and the way of gun and hands back to the ready pose, 12-22), <c>-lr2NoStateFlow</c> (the way from one state to the
    /// next: sprint, a walk turned round, steps down, stops, leaning, change of the gun and of the hold pose, 12-22; LR2Glide).
    /// B354 follow-on (movement and contact, 12-24): <c>-lr2NoMoveFlow</c> (legs, hips and lower spine in every direction),
    /// <c>-lr2NoReadyPose</c> (the gun pulled in at a wall), <c>-lr2NoBumps</c> (knocks against walls and soldiers, no running on the
    /// spot), <c>-lr2NoStairs</c> (feet on treads, holding to the ramp), <c>-lr2NoSmoothSlide</c>, and <c>-lr2NoWallBlock</c>, which
    /// turns off only the rule that a gun leaning on a wall does not fire; <c>-lr2NoFalls</c> (the poses in the air
    /// and the landings from a height); <c>-lr2NoEyeWall</c> (the eye stops short of a wall). What changes where a soldier is or whether he may fire goes
    /// through <see cref="LR2MoveRules"/>, so that a match has the host's rules. A server for people (no player of its own) has the
    /// switches on like its clients: its hit boxes sit on the bones they see.
    /// </summary>
    public static class LR2Anim
    {
        private static bool? s_on, s_bob, s_legs, s_gun, s_reload, s_flow;
        private static bool? s_moveFlow, s_ready, s_bumps, s_stairs, s_slide, s_wallBlock;
        private static bool? s_falls, s_eyeWall;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            s_on = s_bob = s_legs = s_gun = s_reload = s_flow = null;
            s_moveFlow = s_ready = s_bumps = s_stairs = s_slide = s_wallBlock = s_falls = null;
        }

        public static bool Enabled => s_on ??= !LR2RunFlags.HasFlag("-lr2NoBodyAnim") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.ServesPeople || LR2RunFlags.HasFlag("-lr2BodyAnim"));
        public static bool CameraBeat => s_bob ??= Enabled && !LR2RunFlags.HasFlag("-lr2RawBob");
        public static bool Legs => s_legs ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoLegs");
        public static bool GunWeight => s_gun ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoGunWeight");
        public static bool ReloadReturn => s_reload ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoReloadReturn");
        public static bool StateFlow => s_flow ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoStateFlow");
        public static bool MoveFlow => s_moveFlow ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoMoveFlow");
        /// <summary>Needs the new wall layer, which is the only one with these poses (LR2GunAtWall).</summary>
        public static bool ReadyPose => s_ready ??= Enabled && LR2.Weapons.LR2GunAtWall.Enabled && !LR2RunFlags.HasFlag("-lr2NoReadyPose");
        public static bool Bumps => s_bumps ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoBumps");
        public static bool Stairs => s_stairs ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoStairs");
        public static bool SmoothSlide => s_slide ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoSmoothSlide");
        public static bool WallBlock => s_wallBlock ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoWallBlock");
        /// <summary>Poses in the air and graded landings (LR2Falls) and what a heavy landing costs (LR2MoveRules.Falls).</summary>
        public static bool Falls => s_falls ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoFalls");
        /// <summary>The eye stops short of a wall (LR2EyeWall).</summary>
        public static bool EyeWall => s_eyeWall ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoEyeWall");
    }
}
