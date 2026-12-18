using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// 12-16 (Unity 6000.7): a player build came out "Succeeded", and every component of the game was missing in it. Unity keeps a
    /// list of source files in each assembly and finds the class of a script with it. All editors of one version share one C#
    /// compile server. It had compiled another copy of the project just before and wrote that list with the wrong folder, so no
    /// script had a class any more. Cure: close the other editor, delete Library/Bee and Library/ScriptAssemblies and start again.
    /// </summary>
    public static class LR2ScriptCheck
    {
        /// <summary>Script files of the game that hold a component or an asset class and have no class in Unity.</summary>
        public static List<string> Lost()
        {
            var known = new HashSet<string>();
            foreach (var t in TypeCache.GetTypesDerivedFrom<MonoBehaviour>()) known.Add(t.Name);
            foreach (var t in TypeCache.GetTypesDerivedFrom<ScriptableObject>()) known.Add(t.Name);
            var lost = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/LR2/Runtime", "Assets/Kinemation", "Assets/KinemationDemo" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!known.Contains(Path.GetFileNameWithoutExtension(path))) continue;
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (script == null || script.GetClass() == null) lost.Add(path);
            }
            return lost;
        }

        /// <summary>Batch entry: exit code 1 when scripts are lost.</summary>
        public static void Batch()
        {
            var lost = Lost();
            Debug.Log($"[LR2] Batch: scripts without a class: {lost.Count} {string.Join(", ", lost.GetRange(0, Mathf.Min(5, lost.Count)))}");
            if (Application.isBatchMode) EditorApplication.Exit(lost.Count > 0 ? 1 : 0);
        }
    }
}
