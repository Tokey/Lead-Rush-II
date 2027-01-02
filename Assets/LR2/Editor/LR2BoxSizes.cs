using UnityEditor;
using UnityEditor.Build.Content;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.EditorTools
{
    /// <summary>
    /// Some prefabs of the art packs carry box colliders with a negative size (the lantern pole and the crane of Saltworks: size y below
    /// zero). The physics takes the size without its sign and says so with a warning for every such box at every load of the map. While a
    /// player is built the sign is taken off: the boxes are the same, and the log stays quiet. The pack is not part of the repository,
    /// so its files are left as they are.
    /// </summary>
    public sealed class LR2BoxSizes : AssetPostprocessor
    {
        /// <summary>Raise after every change here, else the kept scenes stay in use.</summary>
        private const uint Version = 1;

        public override uint GetVersion() => Version;

        public void OnProcessScene(Scene scene, SceneImportContext why)
        {
            if (why.loadingReason != ProcessSceneMode.PlayerBuild) return;
            int turned = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var box in root.GetComponentsInChildren<BoxCollider>(true))
                {
                    Vector3 s = box.size;
                    if (s.x >= 0f && s.y >= 0f && s.z >= 0f) continue;
                    box.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                    turned++;
                }
            if (turned > 0) Debug.Log($"[LR2] build: {turned} box colliders of negative size turned in {scene.name}");
        }
    }
}
