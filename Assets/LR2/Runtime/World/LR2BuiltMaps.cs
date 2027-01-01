using System.Collections.Generic;
using LR2.Game;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LR2.World
{
    /// <summary>
    /// The maps that are built when the match loads (B431, B432). Their scene file is a shell, a copy of the Aim Lab's (match systems, sun,
    /// volume, camera); the map's host puts the shell's scenery away and builds the map in its first <c>Start</c>, behind the loading curtain.
    /// A new map of this kind needs one line here, its entries in <see cref="LR2Session"/> (scene, name, description: append only, the index
    /// is the map's number in the network, NetMsg.Protocol), a colour in MainMenuController, a menu picture, and a host that asks
    /// <see cref="Baked"/>. The build list, the shell scenes, the loading bar and the walls follow from this list.
    /// </summary>
    public static class LR2BuiltMaps
    {
        public readonly struct Map
        {
            public readonly string scene, root;
            public Map(string scene, string root) { this.scene = scene; this.root = root; }
        }

        public static readonly Map[] All =
        {
            new Map(Jungle.JunglePlan.SceneName, Jungle.LR2JungleBuild.RootName),
            new Map(Desert.DesertPlan.SceneName, Desert.LR2DesertBuild.RootName),
            // next, when their lane is in: new Map(Mars.MarsPlan.SceneName, Mars.MarsPlan.RootName), new Map(Moon.MoonPlan.SceneName, Moon.MoonPlan.RootName)
        };

        public static bool Is(string scene)
        {
            foreach (var m in All) if (m.scene == scene) return true;
            return false;
        }

        /// <summary>True when the scene file holds the finished map (an editor bake) and not only the shell.</summary>
        public static bool Baked(Scene scene)
        {
            foreach (var m in All)
            {
                if (m.scene != scene.name) continue;
                foreach (var g in scene.GetRootGameObjects()) if (g.name == m.root) return true;
            }
            return false;
        }

        /// <summary>The same question for the name that the menus show.</summary>
        public static bool IsShownName(string display)
        {
            int i = System.Array.IndexOf(LR2Session.MapDisplayNames, display);
            return i >= 0 && Is(LR2Session.MapScenes[i]);
        }

        // ------------------------------------------------------------------------------------------------ what a map leaves behind

        /// <summary>Everything that stays in memory until somebody destroys it, before a map is built.</summary>
        internal static HashSet<Object> Kept()
        {
            var set = new HashSet<Object>();
            foreach (var o in Lasting()) set.Add(o);
            return set;
        }

        /// <summary>After the build: the meshes, materials and pictures made since <paramref name="before"/> lose the mark that keeps them in
        /// memory for good. While something still points to them they stay; once the map is left Unity's own sweep takes them.</summary>
        internal static void LetGo(HashSet<Object> before)
        {
            int n = 0;
            foreach (var o in Lasting())
            {
                if (before.Contains(o)) continue;
                o.hideFlags &= ~HideFlags.DontUnloadUnusedAsset;
                n++;
            }
            Debug.Log($"[LR2] built map: {n} meshes, materials and pictures go with it");
        }

        private static IEnumerable<Object> Lasting()
        {
            foreach (var o in Resources.FindObjectsOfTypeAll<Mesh>()) if ((o.hideFlags & HideFlags.DontUnloadUnusedAsset) != 0) yield return o;
            foreach (var o in Resources.FindObjectsOfTypeAll<Material>()) if ((o.hideFlags & HideFlags.DontUnloadUnusedAsset) != 0) yield return o;
            foreach (var o in Resources.FindObjectsOfTypeAll<Texture>()) if (!(o is RenderTexture) && (o.hideFlags & HideFlags.DontUnloadUnusedAsset) != 0) yield return o;
        }
    }
}
