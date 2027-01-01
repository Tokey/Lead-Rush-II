using LR2.Core;

namespace LR2.FX
{
    /// <summary>
    /// Realism pass of the effects (12-26, "turn all graphical and motion elements in the game more real"). Every new look has a
    /// switch that brings the earlier one back for a before and after; <c>-lr2OldFx</c> brings back all of them. Looks only.
    /// </summary>
    public static class LR2RealFx
    {
        private static int s_holes = -1, s_blood = -1, s_mist = -1, s_blast = -1, s_tracers = -1, s_hits = -1, s_flash = -1, s_brass = -1, s_steps = -1, s_rings = -1, s_old = -1, s_fire = -1;
        private static int s_sparse = -1, s_big = -1, s_ball = -1, s_short = -1, s_plume = -1;

        /// <summary>Bullet damage of true size (<c>-lr2OldHoles</c>).</summary>
        public static bool Holes => On(ref s_holes, "-lr2OldHoles");
        /// <summary>Owner 12-30: "Blood mist needs to be more vidible, when players are hit/shot": a red cloud that hangs for most of a
        /// second and a second one out of the back (<c>-lr2ThinMist</c>: the small dark puff of 12-26).</summary>
        public static bool Mist => On(ref s_mist, "-lr2ThinMist");
        /// <summary>12-31: the whole cloud at every hit, with a mist that stands round the man (<c>-lr2OldPlume</c>: bursts of a
        /// random number of puffs, often nearly none).</summary>
        public static bool Plume => On(ref s_plume, "-lr2OldPlume");
        /// <summary>Dark fine blood, splatter stains and pools under the fallen (<c>-lr2OldBlood</c>).</summary>
        public static bool Blood => On(ref s_blood, "-lr2OldBlood");
        /// <summary>A grenade as dirt, dust and a short irregular flash; fuel fire with a hot core and soot (<c>-lr2OldBurst</c>).</summary>
        public static bool Blast => On(ref s_blast, "-lr2OldBurst");
        /// <summary>The short tracer of 12-26 (by day a dash, in the dark at most 5 m, no smoke behind it), only with
        /// <c>-lr2ShortTracers</c>. The owner on 12-27: "The tracers and stuff was better before", so the long glowing streak of B350
        /// is the normal look again, also behind the killcam's round; muzzle flash, hit dust and brass went back with it.
        /// <c>-lr2NewGunFx</c> shows all four looks of 12-26.</summary>
        public static bool Tracers => Asked(ref s_tracers, "-lr2ShortTracers");
        /// <summary>Off unless asked for (<c>-lr2SparseTracers</c>): by day only one round in four is a tracer. The owner wants every one.</summary>
        public static bool SparseTracers => s_sparse < 0 ? (s_sparse = LR2RunFlags.HasFlag("-lr2SparseTracers") ? 1 : 0) == 1 : s_sparse == 1;
        /// <summary>A denser first puff of dust where a round strikes (only with <c>-lr2NewHitDust</c>).</summary>
        public static bool HitDust => Asked(ref s_hits, "-lr2NewHitDust");
        /// <summary>
        /// Owner 12-30: "some of the muzzle flash elements look like bullet trails": no rays, jets or thrown sparks at the muzzle any more,
        /// but a rolling, torn ball of burning gas. <c>-lr2StarFlash</c> brings the star back.
        /// </summary>
        public static bool FireBall => Big && On(ref s_ball, "-lr2StarFlash");
        /// <summary>Owner 12-30: only a round draws a line. The sparks of a hit are short glowing grains, no fan of straight white
        /// lines in front of the gun. <c>-lr2LongSparks</c>: as before.</summary>
        public static bool ShortSparks => On(ref s_short, "-lr2LongSparks");
        /// <summary>A hot irregular core in the muzzle flash, which lights more in the dark (only with <c>-lr2NewFlash</c>).</summary>
        public static bool Flash => Asked(ref s_flash, "-lr2NewFlash");
        /// <summary>Stronger gunfire (B420, 12-28: "the muzzle and tracers were better before"): a large star at the muzzle, a
        /// different one on every shot, a brighter flash light, thicker glowing tracers that light what they pass, more sparks and
        /// larger far hits. <c>-lr2NoBigGunFx</c> brings back the earlier gunfire.</summary>
        public static bool Big => On(ref s_big, "-lr2NoBigGunFx");
        /// <summary>Tarnished brass, thrown harder (only with <c>-lr2NewBrass</c>).</summary>
        public static bool Brass => Asked(ref s_brass, "-lr2NewBrass");
        /// <summary>Hardly any step dust on paving (<c>-lr2OldStepDust</c>).</summary>
        public static bool Steps => On(ref s_steps, "-lr2OldStepDust");
        /// <summary>Small faint rain rings in standing water only, none in the air (<c>-lr2OldRings</c>).</summary>
        public static bool Rings => On(ref s_rings, "-lr2OldRings");
        /// <summary>The damage the maps were built with: pale rosettes become small separate holes and fallen render takes the
        /// wall's dirt (<c>-lr2OldDamage</c>).</summary>
        public static bool Damage => On(ref s_old, "-lr2OldDamage");
        /// <summary>Fire hidden by smoke in front of it, and a barrel fire with depth (<c>-lr2OldFire</c>).</summary>
        public static bool Fire => On(ref s_fire, "-lr2OldFire");

        private static bool Asked(ref int cache, string on)
        {
            if (cache < 0) cache = LR2RunFlags.HasFlag("-lr2NewGunFx") || LR2RunFlags.HasFlag(on) ? 1 : 0;
            return cache == 1;
        }

        private static bool On(ref int cache, string off)
        {
            if (cache < 0) cache = LR2RunFlags.HasFlag("-lr2OldFx") || LR2RunFlags.HasFlag(off) ? 0 : 1;
            return cache == 1;
        }
    }
}
