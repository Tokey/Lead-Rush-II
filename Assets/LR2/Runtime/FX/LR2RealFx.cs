using LR2.Core;

namespace LR2.FX
{
    /// <summary>
    /// Realism pass of the effects (12-26, "turn all graphical and motion elements in the game more real"). Every new look has a
    /// switch that brings the earlier one back for a before and after; <c>-lr2OldFx</c> brings back all of them. Looks only.
    /// </summary>
    public static class LR2RealFx
    {
        private static int s_holes = -1, s_blood = -1, s_blast = -1, s_tracers = -1, s_hits = -1, s_flash = -1, s_brass = -1, s_steps = -1, s_rings = -1;

        /// <summary>Bullet damage of true size (<c>-lr2OldHoles</c>).</summary>
        public static bool Holes => On(ref s_holes, "-lr2OldHoles");
        /// <summary>Dark fine blood, splatter stains and pools under the fallen (<c>-lr2OldBlood</c>).</summary>
        public static bool Blood => On(ref s_blood, "-lr2OldBlood");
        /// <summary>A grenade as dirt, dust and a short irregular flash; fuel fire with a hot core and soot (<c>-lr2OldBurst</c>).</summary>
        public static bool Blast => On(ref s_blast, "-lr2OldBurst");
        /// <summary>By day a short dash on every fourth round, no hanging smoke (<c>-lr2AllTracers</c>).</summary>
        public static bool Tracers => On(ref s_tracers, "-lr2AllTracers");
        /// <summary>A denser first puff of dust where a round strikes (<c>-lr2OldHitDust</c>).</summary>
        public static bool HitDust => On(ref s_hits, "-lr2OldHitDust");
        /// <summary>A hot irregular core in the muzzle flash, which lights more in the dark (<c>-lr2OldFlash</c>).</summary>
        public static bool Flash => On(ref s_flash, "-lr2OldFlash");
        /// <summary>Tarnished brass, thrown harder (<c>-lr2OldBrass</c>).</summary>
        public static bool Brass => On(ref s_brass, "-lr2OldBrass");
        /// <summary>Hardly any step dust on paving (<c>-lr2OldStepDust</c>).</summary>
        public static bool Steps => On(ref s_steps, "-lr2OldStepDust");
        /// <summary>Small faint rain rings in standing water only, none in the air (<c>-lr2OldRings</c>).</summary>
        public static bool Rings => On(ref s_rings, "-lr2OldRings");

        private static bool On(ref int cache, string off)
        {
            if (cache < 0) cache = LR2RunFlags.HasFlag("-lr2OldFx") || LR2RunFlags.HasFlag(off) ? 0 : 1;
            return cache == 1;
        }
    }
}
