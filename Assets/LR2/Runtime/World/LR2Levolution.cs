using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// 12-22 (brief "more destruction"): one large thing on a map that the players can bring down, and that changes the map when it falls.
    /// On Foundry an old brick chimney (<see cref="LR2OldStack"/>) between the yard and the north pump hall.
    /// <para>Built while the map loads, as <see cref="LR2RangeShelters"/>: the map file, its fingerprint and every automated run stay as they
    /// were. It falls when too little of its foot is left; what breaks the foot are the holes of <see cref="WallBreach"/> (grenades, burning
    /// drums, rounds). Which way it goes and how it breaks up come from the wound and one number, both in the BIG_FALL row, so a replay of
    /// the match shows the same fall. A match log without a BIG_STANDS row is from before: its replay takes the chimney away.</para>
    /// Off with <c>-lr2NoLevolution</c>; automated runs only with <c>-lr2Levolution</c> (it falls only with <c>-lr2Breach -lr2Collapse</c> too).
    /// Not in network matches: the server does not decide holes and falls yet; <see cref="Fall"/> takes what it would have to send.
    /// </summary>
    public static class LR2Levolution
    {
        public static bool Enabled => !LR2RunFlags.HasFlag("-lr2NoLevolution") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Levolution"))
                                      && LR2.Net.NetGame.Instance == null;

        /// <summary>Falls in this map, for checks.</summary>
        public static int Falls { get; internal set; }
        /// <summary>What happened last, for the log and the picture runs.</summary>
        public static string Last { get; internal set; } = "";
        internal static readonly List<LR2OldStack> Stacks = new List<LR2OldStack>();

        /// <summary>One way a stack may fall: checked on the map to be clear of the places where soldiers appear.</summary>
        internal sealed class Way
        {
            public float azimuth;               // degrees, 0 = +z, 90 = +x
            public string wall, roof;           // under the parent: a building's wall and roof in the way
            public float wallAt, roofAt;        // how far from the foot
            public Vector3 roofHole;
            public float holeLong, holeWide;
        }

        internal sealed class Site
        {
            public string scene, parent, bricks, cap;
            public Vector3 foot;
            public Way[] ways;
        }

        private static readonly Site[] Sites =
        {
            new Site
            {
                scene = "LR2_Foundry", parent = "Environment/Structures", bricks = "NorthPumpHall/WallS/Seg0", cap = "NorthPumpHall/Roof",
                foot = new Vector3(-17.6f, 0f, 12.4f),
                ways = new[]
                {
                    // along the west side of the hall
                    new Way { azimuth = 0f },
                    // through the hall's south wall and roof
                    new Way
                    {
                        azimuth = 63f, wall = "NorthPumpHall/WallS/Seg0", wallAt = 7.93f, roof = "NorthPumpHall/Roof", roofAt = 8.6f,
                        roofHole = new Vector3(-8.2f, 6.3f, 17.1f), holeLong = 3.9f, holeWide = 1.7f
                    },
                    // across the yard
                    new Way { azimuth = 122f },
                    // to the west edge
                    new Way { azimuth = 272f },
                }
            },
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            Falls = 0;
            Last = "";
            Stacks.Clear();
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;       // the editor gives the first map of a run a number of its own
            Stacks.Clear();
            Falls = 0;
            Last = "";
            if (!Enabled) return;
            foreach (var site in Sites)
                if (site.scene == scene.name) Make(site, scene);
        }

        private static void Make(Site site, Scene scene)
        {
            float from = Time.realtimeSinceStartup;
            try
            {
                var stack = LR2OldStack.Build(site, scene);
                if (stack == null) { Debug.LogWarning($"[LR2] Levolution: {scene.name} has no place for the old stack"); return; }
                Stacks.Add(stack);
                LR2StackSounds.Warm();
                _ = LR2WallDust.Enabled;       // makes its systems
                Debug.Log(System.FormattableString.Invariant($"[LR2] Levolution: old stack on {scene.name} at {site.foot}, {(Time.realtimeSinceStartup - from) * 1000f:0} ms"));
            }
            catch (System.Exception e) { Debug.LogWarning("[LR2] Levolution failed: " + e); }
        }

        /// <summary>Brings a stack down now: the same three numbers give the same fall on every machine.</summary>
        internal static bool Fall(int stack, int way, int seed, Combatant by) =>
            stack >= 0 && stack < Stacks.Count && Stacks[stack] != null && Stacks[stack].Begin(way, seed, by, replay: false);

        // ------------------------------------------------------------------------------------------------ replays

        /// <summary>The replay's map is ready. <paramref name="stood"/>: the match had the stack. The log decides, not the switches of
        /// this game: a match that had it gets it, also in a scripted replay or with <c>-lr2NoLevolution</c>.</summary>
        internal static void ReplayPrepare(bool stood)
        {
            if (stood && Stacks.Count == 0)
            {
                var scene = SceneManager.GetActiveScene();
                foreach (var site in Sites) if (site.scene == scene.name) Make(site, scene);
            }
            foreach (var s in Stacks)
            {
                if (s == null) continue;
                s.ReplaySet(null, 0f);
                s.gameObject.SetActive(stood);
            }
        }

        /// <summary>The world of a moment: the stack stands (<paramref name="extra"/> null), or this BIG_FALL row began so many seconds ago.</summary>
        internal static void ReplaySet(string extra, float since)
        {
            foreach (var s in Stacks) if (s != null && s.gameObject.activeSelf) s.ReplaySet(extra, since);
        }

        /// <summary>The row came up in the course of the clip.</summary>
        internal static void ReplayFall(string extra)
        {
            foreach (var s in Stacks)
                if (s != null && s.gameObject.activeSelf && LR2OldStack.Read(extra, out int way, out int seed)) s.Begin(way, seed, null, replay: true);
        }
    }
}
