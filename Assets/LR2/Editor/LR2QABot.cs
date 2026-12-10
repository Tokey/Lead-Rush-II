using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// Batch entry point for <see cref="LR2.World.LR2QABotRunner"/>: opens the requested <c>-lr2Scene</c>
    /// (default <c>LR2_Saltworks.unity</c>) and enters PlayMode for automated visual, audio &amp; mechanics QA.
    /// </summary>
    [InitializeOnLoad]
    public static class LR2QABot
    {
        private const string KeyActive = "LR2QABot.Active";
        private const string KeyDone = "LR2QABot.Done";
        private const string KeyExitCode = "LR2QABot.ExitCode";
        private const string KeyPrevRunInBg = "LR2QABot.PrevRunInBg";
        private static Type _cachedGameViewType;
        private static EditorWindow _cachedGameView;

        static LR2QABot()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.update -= PumpGameViewWhileActive;
            EditorApplication.update += PumpGameViewWhileActive;
        }

        private static void FocusAndRepaintGameView()
        {
            try
            {
                if (_cachedGameViewType == null)
                    _cachedGameViewType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
                if (_cachedGameViewType == null) return;
                if (_cachedGameView == null)
                    _cachedGameView = EditorWindow.GetWindow(_cachedGameViewType);
                if (_cachedGameView != null)
                {
                    _cachedGameView.Show();
                    _cachedGameView.Focus();
                    _cachedGameView.Repaint();
                }
            }
            catch
            {
                // Ignore window-focus errors when running headless.
            }
        }

        private static void PumpGameViewWhileActive()
        {
            if (!SessionState.GetBool(KeyActive, false) || !EditorApplication.isPlaying) return;
            if (_cachedGameView == null) FocusAndRepaintGameView();
            else _cachedGameView.Repaint();
        }

        public static void RunBatch()
        {
            AssetDatabase.DisallowAutoRefresh(); // R12: never recompile mid-PlayMode run
            string scenePath = LR2MapBuilder.ScenePath;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-lr2Scene" && File.Exists(args[i + 1])) scenePath = args[i + 1];

            SessionState.SetBool(KeyActive, true);
            SessionState.SetBool(KeyDone, false);
            SessionState.SetInt(KeyExitCode, 0);
            SessionState.SetBool(KeyPrevRunInBg, Application.runInBackground);
            Application.runInBackground = true; // keep visible QA stepping if game view loses OS focus
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            FocusAndRepaintGameView();
            Debug.Log($"[LR2 QABot] Starting visible QA for {scenePath}");
            EditorSceneManager.playModeStartScene = null; // QA bot targets specific scenes directly
            EditorSceneManager.OpenScene(scenePath);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(KeyActive, false))
            {
                Application.runInBackground = true;
                FocusAndRepaintGameView();
                return;
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
            if (!SessionState.GetBool(KeyActive, false) || !SessionState.GetBool(KeyDone, false)) return;

            Application.runInBackground = SessionState.GetBool(KeyPrevRunInBg, false);
            SessionState.SetBool(KeyActive, false);
            SessionState.SetBool(KeyDone, false);
        }
    }
}
