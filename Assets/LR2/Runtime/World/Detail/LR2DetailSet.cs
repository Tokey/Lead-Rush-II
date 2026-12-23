using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>The materials that all detail shares (<see cref="DetailMaterials"/>). Not every scene uses each of them, so this list in
    /// Resources/LR2/LR2DetailSet.asset puts them into the build.</summary>
    public sealed class LR2DetailSet : ScriptableObject
    {
        public Material[] materials = System.Array.Empty<Material>();
        public static LR2DetailSet Load() => Resources.Load<LR2DetailSet>("LR2/LR2DetailSet");
    }
}
