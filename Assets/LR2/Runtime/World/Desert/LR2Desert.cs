using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World.Desert
{
    /// <summary>
    /// B432: Desert map. Built by one deterministic generator (<see cref="LR2DesertBuild"/>) for both the editor bake
    /// (<c>LR2_Desert</c>) and the run-time trial (<c>-lr2Desert</c> inside <c>LR2_AimLab</c>), mirroring <c>LR2City</c>.
    /// Leaves the five existing maps untouched.
    /// </summary>
    public static class LR2Desert
    {
        public const string TrialScene = "LR2_AimLab";

        public static bool Built { get; internal set; }
        public static Transform Root { get; internal set; }
        public static DesertContext Context { get; internal set; }

        internal static LR2.Game.MatchManager Waiting;

        public static bool Trial => LR2RunFlags.HasFlag("-lr2Desert");

        public static bool Is(Scene scene) => scene.name == DesertPlan.SceneName || (scene.name == TrialScene && Trial);

        public static string Key(Scene scene) => Is(scene) ? DesertPlan.SceneName : scene.name;

        /// <summary>True when the scene file holds the finished map (the editor bake). Without it the scene is a shell, a copy of the
        /// trial's scene under the map's own name, and the map is built at load just as in the trial.</summary>
        internal static bool Baked(Scene scene)
        {
            if (scene.name != DesertPlan.SceneName) return false;
            foreach (var g in scene.GetRootGameObjects()) if (g.name == LR2DesertBuild.RootName) return true;
            return false;
        }

        /// <summary>Called from <see cref="LR2CoverWear"/> (an existing sceneLoaded hook).</summary>
        internal static void OnMapLoaded(Scene scene)
        {
            Built = false;
            Root = null;
            Context = null;
            DesertSandstorm.ResetStatic();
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
                    foreach (var s in g.GetComponentsInChildren<DesertSpawnSet>(true)) s.Apply();
            }

            var go = new GameObject("[LR2 Desert]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LR2DesertHost>();
        }
    }
}
