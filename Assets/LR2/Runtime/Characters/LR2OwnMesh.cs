using UnityEngine;

namespace LR2.Characters
{
    /// <summary>A mesh that was made for this object alone: it goes when the object goes.</summary>
    public sealed class LR2OwnMesh : MonoBehaviour
    {
        [System.NonSerialized] public Mesh mesh;
        private void OnDestroy() { if (mesh != null) Destroy(mesh); }
    }
}
