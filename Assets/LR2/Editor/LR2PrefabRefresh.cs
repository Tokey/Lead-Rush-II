using UnityEditor;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// Keeps prefabs in step with the defaults written in the scripts.
    /// A serialized field that is not written in a prefab file takes its value from Unity's imported copy of the prefab
    /// (Library), which holds the default the script had when the prefab was last imported. Changing the default in the
    /// script later does not re-import the prefab, so the old value stays in play mode and in player builds
    /// (measured 12-15: LR2Firearm.ironSwingKeep was 0.04 in the script and 0.12 in every run).
    /// </summary>
    internal static class LR2PrefabRefresh
    {
        /// <summary>Re-imports every LR2 prefab, so fields that are not in the prefab file take the script's current default.</summary>
        public static int ReimportAll()
        {
            int n = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/LR2/Prefabs" }))
                {
                    AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
                    n++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            Debug.Log($"[LR2] Prefab refresh: {n} prefabs re-imported (script defaults applied to fields the prefab files do not hold).");
            return n;
        }

        /// <summary>
        /// Copies the named serialized fields from a new instance of the component's script to <paramref name="target"/>:
        /// for values that are tuned in the script and must not stay frozen in a prefab file once a builder has saved it.
        /// </summary>
        public static void ApplyScriptDefaults(Component target, params string[] fields)
        {
            if (target == null || fields == null || fields.Length == 0) return;
            var temp = new GameObject("LR2_ScriptDefaults") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                temp.SetActive(false);
                var fresh = temp.AddComponent(target.GetType());
                if (fresh == null) return;
                var src = new SerializedObject(fresh);
                var dst = new SerializedObject(target);
                foreach (string f in fields)
                {
                    var sp = src.FindProperty(f);
                    if (sp == null) { Debug.LogWarning($"[LR2] ApplyScriptDefaults: {target.GetType().Name} has no serialized field '{f}'."); continue; }
                    dst.CopyFromSerializedProperty(sp);
                }
                dst.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(target);
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }
    }
}
