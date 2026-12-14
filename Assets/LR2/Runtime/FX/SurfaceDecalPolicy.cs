using LR2.Combat;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>Central surface-to-decal policy used by impact and QA code.</summary>
    public static class SurfaceDecalPolicy
    {
        public static bool ShouldProject(SurfaceType surface)
        {
            return surface != SurfaceType.Water && surface != SurfaceType.Fabric;
        }

        public static string Variant(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.Metal: return "Metal";
                case SurfaceType.Concrete: return "Concrete";
                case SurfaceType.Wood: return "Wood";
                case SurfaceType.Dirt: return "Dirt";
                case SurfaceType.Glass: return "Glass";
                case SurfaceType.Plastic: return "Plastic";
                case SurfaceType.Fabric: return "Fabric";
                case SurfaceType.Water: return "Water";
                default: return "Default";
            }
        }

        // Review (12-14): 0.24 m was too deep. HDRP applies a projector's angle fade only with decal layers on, and they are
        // off in all three HDRP assets, so a deep box printed holes on the back of thin walls and on nearby faces.
        public static float Depth(SurfaceType surface) => surface == SurfaceType.Glass ? 0.06f : 0.16f;
    }
}
