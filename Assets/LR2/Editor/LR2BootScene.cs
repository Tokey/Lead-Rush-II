using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.EditorTools
{
    /// <summary>
    /// B319: the boot scene (LR2_Boot), first in the build. It holds only a camera; the loading curtain and the boot runner are
    /// made in code when it loads (LR2LoadingIntro, LR2Boot). Made if it is missing and put first in the build list before every
    /// player build. Unity's own splash is switched off so the game's curtain is the first thing on screen.
    /// </summary>
    public static class LR2BootScene
    {
        public const string Path = "Assets/LR2/Scenes/LR2_Boot.unity";

        [MenuItem("LR2/Boot Scene (make and put first)")]
        public static void Ensure()
        {
            if (!File.Exists(Path))
            {
                // the new scene takes the place of the open one, so changes in it are offered for saving first
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    Debug.LogWarning("[LR2] B319 boot scene not made (cancelled)");
                    return;
                }
                var prev = EditorSceneManager.GetActiveScene().path;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var cam = new GameObject("Boot Camera").AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.035f, 0.042f, 0.055f, 1f);   // the curtain's colour
                cam.cullingMask = 0;
                cam.tag = "Untagged";
                SceneManager.MoveGameObjectToScene(cam.gameObject, scene);
                EditorSceneManager.SaveScene(scene, Path);
                Debug.Log("[LR2] B319 boot scene made: " + Path);
                if (!string.IsNullOrEmpty(prev) && File.Exists(prev)) EditorSceneManager.OpenScene(prev, OpenSceneMode.Single);
            }
            var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(Path, true) };
            foreach (var s in EditorBuildSettings.scenes)
                if (s != null && s.path != Path) list.Add(s);
            EditorBuildSettings.scenes = list.ToArray();
            if (PlayerSettings.SplashScreen.show)
            {
                PlayerSettings.SplashScreen.show = false;
                Debug.Log("[LR2] B319 Unity splash off: the boot curtain is the first screen");
            }
        }
    }
}
