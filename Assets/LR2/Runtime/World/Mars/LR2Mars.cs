using UnityEngine.AI;
using LR2.Core;
using LR2.Game;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: Redrock Pit entry point. Runs inside <c>LR2_AimLab</c> when <c>-lr2Mars</c> is set,
    /// or natively inside baked scene <c>LR2_Mars</c>. Leaves the five existing maps untouched.
    /// </summary>
    public static class LR2Mars
    {
        public const string TrialScene = "LR2_AimLab";

        public static bool Built { get; internal set; }
        public static Transform Root { get; internal set; }
        public static MarsContext Context { get; internal set; }
        internal static MatchManager Waiting;

        public static bool Trial => LR2Edition.Research && LR2RunFlags.HasFlag("-lr2Mars");

        public static bool Is(Scene scene) =>
            scene.name == MarsPlan.SceneName || (scene.name == TrialScene && Trial);

        public static string Key(Scene scene) => Is(scene) ? MarsPlan.SceneName : scene.name;

        internal static void OnMapLoaded(Scene scene)
        {
            Built = false;
            Root = null;
            Context = null;
            Waiting = null;
            if (!Is(scene)) return;

            // Ensure H1 world rules switch to Mars even when running the -lr2Mars AimLab trial
            LR2World.ApplyScene(MarsPlan.SceneName);

            if (!LR2BuiltMaps.Baked(scene))
            {
                foreach (var g in scene.GetRootGameObjects())
                    foreach (var m in g.GetComponentsInChildren<MatchManager>(true))
                    {
                        m.enabled = false;
                        Waiting = m;
                    }
            }
            else
            {
                foreach (var g in scene.GetRootGameObjects())
                    foreach (var s in g.GetComponentsInChildren<MarsSpawnSet>(true)) s.Apply();
            }

            var go = new GameObject("[LR2 Mars]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LR2MarsHost>();
        }
    }

    /// <summary>Deterministic generator shared between runtime trial and editor bake.</summary>
    public static class LR2MarsBuild
    {
        public static MarsContext Build(Transform root, bool editor)
        {
            var c = new MarsContext { Editor = editor };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string times = "";
            void Lap(string what) { times += $" {what} {clock.ElapsedMilliseconds}"; clock.Restart(); }
            c.Root = root != null ? root : new GameObject(MarsPlan.RootName).transform;
            var env = Under(c.Root, "Environment");
            c.Structures = Under(env, "Structures");
            c.Props = Under(env, "Props");
            c.Background = Under(env, "Background");
            c.Gameplay = Under(c.Root, "Gameplay");

            MarsTex.Prewarm();
            MarsTerrain.Build(c);
            Lap("terrain");
            MarsStructures.Build(c);
            Lap("buildings");
            MarsLayout.Build(c);
            Lap("layout");
            MarsDressing.Build(c);
            Lap("dressing");
            MarsScatter.Build(c);
            Lap("scatter");
            foreach (MarsMat m in System.Enum.GetValues(typeof(MarsMat))) if (m != MarsMat.Count) c.Mat(m);
            Lap("materials");
            c.Finish();
            Lap("merge");
            MarsGameplay.Build(c);
            MarsStones.Settle(c);
            Debug.Log("[LR2] MARS laps (ms):" + times);
            return c;
        }

        public static int AfterGeometry(MarsContext c)
        {
            Physics.SyncTransforms();
            float x = MarsPlan.HalfX, z = MarsPlan.HalfZ;
            NoWalk(c, new Vector3(0f, 0f, -z - 18f), new Vector3(200f, 50f, 36f));
            NoWalk(c, new Vector3(0f, 0f, z + 18f), new Vector3(200f, 50f, 36f));
            NoWalk(c, new Vector3(-x - 18f, 0f, 0f), new Vector3(36f, 50f, 200f));
            NoWalk(c, new Vector3(x + 18f, 0f, 0f), new Vector3(36f, 50f, 200f));

            var surface = c.Root.gameObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle, LR2Layers.PlayerClip);
            surface.BuildNavMesh();

            int cover = MarsGameplay.CoverPoints(c);
            MarsMinimap.Place(c);
            return cover;
        }

        private static void NoWalk(MarsContext c, Vector3 pos, Vector3 size)
        {
            var go = MarsContext.Child(c.Gameplay, "NoWalk").gameObject;
            go.transform.position = pos;
            var v = go.AddComponent<NavMeshModifierVolume>();
            v.center = Vector3.zero;
            v.size = size;
            v.area = 1;
        }

        private static Transform Under(Transform parent, string name)
        {
            var t = parent.Find(name);
            return t != null ? t : MarsContext.Child(parent, name);
        }
    }
}
