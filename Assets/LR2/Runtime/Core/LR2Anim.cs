namespace LR2.Core
{
    /// <summary>
    /// B354: the switches of the new body animation. Like the body springs (LR2BodyMotion) it is on in live play and off in
    /// scripted runs, so old bench numbers stay comparable; <c>-lr2BodyAnim</c> turns it on there and <c>-lr2NoBodyAnim</c>
    /// turns it off everywhere. One more switch for each part, to compare: <c>-lr2RawBob</c> (camera beat), <c>-lr2NoLegs</c>
    /// (captured leg motion), <c>-lr2NoGunWeight</c> (inertia of the gun at the hip).
    /// </summary>
    public static class LR2Anim
    {
        private static bool? s_on, s_bob, s_legs, s_gun;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => s_on = s_bob = s_legs = s_gun = null;

        public static bool Enabled => s_on ??= !LR2RunFlags.HasFlag("-lr2NoBodyAnim") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2BodyAnim"));
        public static bool CameraBeat => s_bob ??= Enabled && !LR2RunFlags.HasFlag("-lr2RawBob");
        public static bool Legs => s_legs ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoLegs");
        public static bool GunWeight => s_gun ??= Enabled && !LR2RunFlags.HasFlag("-lr2NoGunWeight");
    }
}
