using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B279: runs a scripted part of the game in the editor's play mode without a window, so a change can be looked at without building a player:
    /// <c>Unity -batchmode -projectPath … -executeMethod LR2.EditorTools.LR2PlayBatch.Run -lr2PresentDrive LR2_Foundry -lr2PairShots -lr2OutDir …</c>
    /// (no -quit). The script that runs ends the editor with its own result.
    /// </summary>
    public static class LR2PlayBatch
    {
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-lr2PresentDrive");
            string scene = i >= 0 && i + 1 < args.Length ? args[i + 1] : "LR2_Foundry";
            string path = $"Assets/LR2/Scenes/{scene}.unity";
            if (!File.Exists(path)) { Debug.LogError("[LR2] PLAY BATCH: no scene at " + path); EditorApplication.Exit(2); return; }
            AssetDatabase.DisallowAutoRefresh();
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static double s_nextCollection;

        /// <summary><c>-lr2GcStress 0.5</c>: a collection that moves objects, twice a second while playing. Shows references the collector does not know.</summary>
        [InitializeOnLoadMethod]
        private static void Stress()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-lr2GcStress");
            if (i < 0 || i + 1 >= args.Length || !double.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double every)) return;
            EditorApplication.update += () =>
            {
                if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < s_nextCollection) return;
                s_nextCollection = EditorApplication.timeSinceStartup + every;
                GC.Collect(2, GCCollectionMode.Forced, true, true);
            };
        }
    }
}
