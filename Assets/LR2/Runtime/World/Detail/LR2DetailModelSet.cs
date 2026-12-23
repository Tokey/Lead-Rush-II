using System;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>The CC0 models as LR2Cc0Import made them, in Resources/LR2/LR2DetailModelSet.asset.</summary>
    public sealed class LR2DetailModelSet : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string id;
            /// <summary>In metres, origin and axes as <see cref="DetailModel"/> says, all levels in it.</summary>
            public Mesh mesh;
            public Material[] materials = Array.Empty<Material>();
        }

        public const string Path = "LR2/LR2DetailModelSet";
        public Entry[] models = Array.Empty<Entry>();
        public Entry Of(string id) { foreach (var e in models) if (e.id == id) return e; return null; }
    }
}
