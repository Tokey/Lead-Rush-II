using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World.City
{
    /// <summary>
    /// B426 (owner, 12-29: "Also fully make a war torn new city (manhattan) map"). The map "Manhattan" is made by one generator
    /// (<see cref="LR2CityBuild"/>) with two users: the editor bakes it into the scene <c>LR2_Manhattan</c>, and with <c>-lr2City</c> it is
    /// built at run time inside the Aim Lab scene, so that C# changes can be seen without a Unity build.
    /// </summary>
    public static class LR2City
    {
        /// <summary>The scene the run-time trial borrows.</summary>
        public const string TrialScene = "LR2_AimLab";

        /// <summary>True once the city stands in the loaded scene, with its colliders and its nav mesh.</summary>
        public static bool Built { get; internal set; }
        /// <summary>"Manhattan" in the loaded scene, or null.</summary>
        public static Transform Root { get; internal set; }
        /// <summary>Set while the trial builds and afterwards, null in the baked scene.</summary>
        public static CityContext Context { get; internal set; }

        /// <summary>The match manager of the trial, held back until the city stands.</summary>
        internal static LR2.Game.MatchManager Waiting;

        public static bool Trial => LR2RunFlags.HasFlag("-lr2City");

        /// <summary>True when the scene is the city, or the Aim Lab that is about to become the city. Right from <c>sceneLoaded</c> on,
        /// so a gate does not have to wait for <see cref="Built"/>.</summary>
        public static bool Is(Scene scene) => scene.name == CityPlan.SceneName || (scene.name == TrialScene && Trial);

        /// <summary>The name every "which map is this" gate must ask for: <c>LR2_Manhattan</c> in the city, else the name of the scene.</summary>
        public static string Key(Scene scene) => Is(scene) ? CityPlan.SceneName : Mars.LR2Mars.Is(scene) ? Mars.MarsPlan.SceneName : Moon.LR2Moon.Is(scene) ? Moon.MoonPlan.SceneName
            : Jungle.LR2Jungle.Is(scene) ? Jungle.JunglePlan.SceneName : Desert.LR2Desert.Is(scene) ? Desert.DesertPlan.SceneName : scene.name;

        /// <summary>From <see cref="LR2CoverWear"/>, an existing sceneLoaded hook: a new start-up hook would not run in the test build.</summary>
        internal static void OnMapLoaded(Scene scene)
        {
            Built = false;
            Root = null;
            Context = null;
            LR2.AI.BotPosts.Clear();
            if (!Is(scene))
            {
                // to compare: the same count of deaths, first contact and reach on an old map
                if (LR2RunFlags.HasFlag("-lr2CityCheck")) new GameObject("[LR2 City check]").AddComponent<CityCheck>().OnlyWatch = true;
                return;
            }
            if (scene.name != CityPlan.SceneName)
            {
                // the match must not begin before the city stands, and a component made now has no sure turn in the round of Starts (12-29:
                // the match manager's came first and put everybody down in the empty range)
                foreach (var g in scene.GetRootGameObjects())
                    foreach (var m in g.GetComponentsInChildren<LR2.Game.MatchManager>(true)) { m.enabled = false; Waiting = m; }
            }
            else foreach (var g in scene.GetRootGameObjects())
                foreach (var s in g.GetComponentsInChildren<CitySpawnSet>(true)) s.Apply();
            var go = new GameObject("[LR2 City]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LR2CityHost>();
        }
    }
}
