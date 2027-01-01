using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World.Jungle
{
    /// <summary>
    /// B431: Jungle map. Built by one deterministic generator (<see cref="LR2JungleBuild"/>) for both the editor bake
    /// (<c>LR2_Jungle</c>) and the run-time trial (<c>-lr2Jungle</c> inside <c>LR2_AimLab</c>), mirroring <c>LR2City</c>.
    /// Leaves the five existing maps untouched.
    /// </summary>
    public static class LR2Jungle
    {
        public const string TrialScene = "LR2_AimLab";

        public static bool Built { get; internal set; }
        public static Transform Root { get; internal set; }
        public static JungleContext Context { get; internal set; }

        internal static LR2.Game.MatchManager Waiting;

        public static bool Trial => LR2RunFlags.HasFlag("-lr2Jungle");

        public static bool Is(Scene scene) => scene.name == JunglePlan.SceneName || (scene.name == TrialScene && Trial);

        public static string Key(Scene scene) => Is(scene) ? JunglePlan.SceneName : scene.name;

        /// <summary>True when the scene file holds the finished map (the editor bake). Without it the scene is a shell, a copy of the
        /// trial's scene under the map's own name, and the map is built at load just as in the trial.</summary>
        internal static bool Baked(Scene scene)
        {
            if (scene.name != JunglePlan.SceneName) return false;
            foreach (var g in scene.GetRootGameObjects()) if (g.name == LR2JungleBuild.RootName) return true;
            return false;
        }

        /// <summary>Called from <see cref="LR2CoverWear"/> (an existing sceneLoaded hook).</summary>
        internal static void OnMapLoaded(Scene scene)
        {
            Built = false;
            Root = null;
            Context = null;
            JungleFoliageCover.Clear();
            if (!Is(scene)) return;

            LR2.AI.BotPosts.Clear();
            if (!Baked(scene))
            {
                foreach (var g in scene.GetRootGameObjects())
                    foreach (var m in g.GetComponentsInChildren<LR2.Game.MatchManager>(true)) { m.enabled = false; Waiting = m; }
            }
            else
            {
                foreach (var g in scene.GetRootGameObjects())
                    foreach (var s in g.GetComponentsInChildren<JungleSpawnSet>(true)) s.Apply();
            }

            var go = new GameObject("[LR2 Jungle]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LR2JungleHost>();
        }
    }
}
