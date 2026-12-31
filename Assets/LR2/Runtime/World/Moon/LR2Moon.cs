using UnityEngine.AI;
using LR2.Core;
using LR2.Game;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World.Moon
{
    /// <summary>
    /// B434: Selena Base entry point. Runs inside <c>LR2_AimLab</c> when <c>-lr2Moon</c> is set,
    /// or natively inside baked scene <c>LR2_Moon</c>. Leaves the five existing maps untouched.
    /// </summary>
    public static class LR2Moon
    {
        public const string TrialScene = "LR2_AimLab";

        public static bool Built { get; internal set; }
        public static Transform Root { get; internal set; }
        public static MoonContext Context { get; internal set; }
        internal static MatchManager Waiting;

        public static bool Trial => LR2RunFlags.HasFlag("-lr2Moon");

        public static bool Is(Scene scene) =>
            scene.name == MoonPlan.SceneName || (scene.name == TrialScene && Trial);

        public static string Key(Scene scene) => Is(scene) ? MoonPlan.SceneName : scene.name;

        internal static void OnMapLoaded(Scene scene)
        {
            Built = false;
            Root = null;
            Context = null;
            Waiting = null;
            if (!Is(scene)) return;

            // Ensure H1 world rules switch to Moon even when running the -lr2Moon AimLab trial
            LR2World.ApplyScene(MoonPlan.SceneName);

            if (scene.name != MoonPlan.SceneName)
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
                    foreach (var s in g.GetComponentsInChildren<MoonSpawnSet>(true)) s.Apply();
            }

            var go = new GameObject("[LR2 Moon]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LR2MoonHost>();
        }
    }

    public static class LR2MoonBuild
    {
        public static MoonContext Build(Transform root, bool editor)
        {
            var c = new MoonContext { Editor = editor };
            c.Root = root != null ? root : new GameObject(MoonPlan.RootName).transform;
            var env = Under(c.Root, "Environment");
            c.Structures = Under(env, "Structures");
            c.Props = Under(env, "Props");
            c.Background = Under(env, "Background");
            c.Gameplay = Under(c.Root, "Gameplay");

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var took = new System.Text.StringBuilder("[LR2] MOON parts (ms):");
            void Part(string name, System.Action build) { long t = clock.ElapsedMilliseconds; build(); took.Append($" {name} {clock.ElapsedMilliseconds - t}"); }
            Part("textures", () => { MoonTextures.PaintAll(); foreach (MoonMat m in System.Enum.GetValues(typeof(MoonMat))) if (m != MoonMat.Count) c.Mat(m); MoonTextures.Earth(); });
            Part("terrain", () => MoonTerrain.Build(c));
            Part("structures", () => MoonStructures.Build(c));
            Part("outside", () => MoonOutside.Build(c));
            Part("lamps", () => { MoonDressing.Build(c); MoonDecals.Build(c); });
            Part("merge", c.Finish);
            MoonGameplay.Build(c);
            Debug.Log(took.ToString());
            return c;
        }

        public static int AfterGeometry(MoonContext c)
        {
            Physics.SyncTransforms();
            float x = MoonPlan.HalfX, z = MoonPlan.HalfZ;
            NoWalk(c, new Vector3(0f, 0f, -z - 18f), new Vector3(200f, 50f, 36f));
            NoWalk(c, new Vector3(0f, 0f, z + 18f), new Vector3(200f, 50f, 36f));
            NoWalk(c, new Vector3(-x - 18f, 0f, 0f), new Vector3(36f, 50f, 200f));
            NoWalk(c, new Vector3(x + 18f, 0f, 0f), new Vector3(36f, 50f, 200f));

            var surface = c.Root.gameObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle, LR2Layers.PlayerClip);
            surface.BuildNavMesh();

            int cover = MoonGameplay.CoverPoints(c);
            MoonMinimap.Place(c);
            return cover;
        }

        private static void NoWalk(MoonContext c, Vector3 pos, Vector3 size)
        {
            var go = MoonContext.Child(c.Gameplay, "NoWalk").gameObject;
            go.transform.position = pos;
            var v = go.AddComponent<NavMeshModifierVolume>();
            v.center = Vector3.zero;
            v.size = size;
            v.area = 1;
        }

        private static Transform Under(Transform parent, string name)
        {
            var t = parent.Find(name);
            return t != null ? t : MoonContext.Child(parent, name);
        }
    }
}
