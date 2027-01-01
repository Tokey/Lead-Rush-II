using UnityEngine.AI;
using System.Diagnostics;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Run-time host for <c>-lr2Jungle</c>: removes Aim Lab scenery, runs <see cref="LR2JungleBuild"/>, bakes NavMesh,
    /// places cover and minimap, starts atmosphere/events/ambience, and releases the waiting <see cref="MatchManager"/>.
    /// In the baked scene it only starts the run-time systems.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class LR2JungleHost : MonoBehaviour
    {
        private void Start()
        {
            var clock = Stopwatch.StartNew();
            var scene = gameObject.scene;
            _built = true;
            if (LR2Jungle.Baked(scene))
            {
                LR2Jungle.Built = true;
                foreach (var g in scene.GetRootGameObjects()) if (g.name == LR2JungleBuild.RootName) LR2Jungle.Root = g.transform;
                AfterBuild();
                return;
            }

            var before = LR2BuiltMaps.Kept();
            ClearHost();
            ForceMatchMode();
            var ctx = LR2JungleBuild.Build(null, false);
            LR2Jungle.Context = ctx;
            LR2Jungle.Root = ctx.Root;
            long built = clock.ElapsedMilliseconds;
            int cover = LR2JungleBuild.AfterGeometry(ctx);
            BorrowCrates(ctx);
            var spawns = ctx.Gameplay.GetComponentInChildren<JungleSpawnSet>();
            if (spawns != null) spawns.Apply();
            long nav = clock.ElapsedMilliseconds;
            LR2Jungle.Built = true;
            Debug.Log($"[LR2] JUNGLE built in {nav} ms (geometry {built}, nav/cover/minimap {nav - built}): {ctx.Solids} solids, "
                + $"{ctx.OwnRenderers} own and {ctx.Merged} merged renderers, {ctx.Triangles} merged tris, {cover} cover points, "
                + $"{JungleFoliageCover.Count} dense plant volumes");
            Debug.Log("[LR2] JUNGLE materials: " + JungleMaterials.Describe());
            AfterBuild();
            LR2BuiltMaps.LetGo(before);
            LR2MapHash.Log(JunglePlan.SceneName, ctx.Root);
            if (LR2Jungle.Waiting != null) LR2Jungle.Waiting.enabled = true;
            LR2Jungle.Waiting = null;
        }

        private void AfterBuild()
        {
            JungleAtmosphere.Begin(this);
            JunglePosts.Build();
            if (LR2RunFlags.HasFlag("-lr2JungleCheck")) gameObject.AddComponent<JungleCheck>();
        }

        private bool _built;

        private void OnDestroy()
        {
            if (!_built) return;   // Root may already be destroyed at scene unload
            Debug.Log("[LR2] JUNGLE unload: pictures and materials freed");
            LR2Jungle.Built = false;
            LR2Jungle.Context = null;
            JungleFoliageCover.Clear();
            JungleMaterials.Forget();
            JungleLandMaterials.Forget();   // the land's painted pictures, some 60 MB
            RuinMats.Forget();
        }

        private void ClearHost()
        {
            foreach (var g in gameObject.scene.GetRootGameObjects())
            {
                foreach (var s in g.GetComponentsInChildren<NavMeshSurface>(true)) { s.RemoveData(); s.enabled = false; }
                foreach (string part in new[] { "Environment", "Gameplay" })
                {
                    var t = g.transform.Find(part);
                    if (t != null) t.gameObject.SetActive(false);
                }
                foreach (var l in g.GetComponentsInChildren<Light>(true)) if (l.type != LightType.Directional) l.gameObject.SetActive(false);
                foreach (var m in g.GetComponentsInChildren<MinimapData>(true)) m.gameObject.SetActive(false);
            }
        }

        private static void ForceMatchMode()
        {
            var s = LR2Session.PendingSettings != null ? LR2Session.PendingSettings : LR2Session.ActiveSettings;
            if (s != null && s.mode != GameModeType.AimLab) return;
            s = ScriptableObject.CreateInstance<MatchSettings>();
            s.name = "MatchSettings_Jungle (runtime)";
            s.mode = GameModeType.TeamDeathmatch;
            s.friendlyBots = 5;
            s.enemyBots = 6;
            s.scoreLimit = 60;
            s.timeLimitSeconds = 600f;
            s.countdownSeconds = 3f;
            LR2Session.PendingSettings = s;
        }

        private void BorrowCrates(JungleContext c)
        {
            AmmoCrate from = null;
            foreach (var g in gameObject.scene.GetRootGameObjects())
                foreach (var a in g.GetComponentsInChildren<AmmoCrate>(true)) if (from == null && !a.IsGrenadeStation) from = a;
            if (from == null) { Debug.LogWarning("[LR2] JUNGLE: no ammunition crate to borrow"); return; }
            var home = JungleContext.Child(c.Gameplay, "Crates");
            foreach (var p in JunglePlan.Crates)
            {
                var copy = Instantiate(from.gameObject, new Vector3(p.x, JunglePlan.GroundY(p.x, p.z), p.z), Quaternion.identity, home);
                copy.name = from.name;
                copy.SetActive(true);
            }
        }
    }

    public static class LR2JungleBuild
    {
        public const string RootName = "Jungle";

        public static JungleContext Build(Transform root, bool editor)
        {
            JungleFoliageCover.Clear();
            var c = new JungleContext { Editor = editor };
            c.Root = root != null ? root : new GameObject(RootName).transform;
            var env = Under(c.Root, "Environment");
            c.Structures = Under(env, "Structures");
            c.Props = Under(env, "Props");
            c.Background = Under(env, "Background");
            c.Nature = Under(env, "Nature");
            c.Gameplay = Under(c.Root, "Gameplay");
            // the pictures are painted on other threads while the things people built go up
            JungleGreenAtlas.PaintAhead();
            JungleTerrain.Paint(c);
            JungleStructures.Build(c);
            JungleDressing.Build(c);
            JungleTerrain.Build(c);
            var green = System.Diagnostics.Stopwatch.StartNew();
            JungleGreen.Field(c);
            long greenField = green.ElapsedMilliseconds;
            JungleEvents.Build(c);
            JungleRuinDress.Events(c);
            c.Finish();
            green.Restart();
            JungleGreen.Beyond(c);
            UnityEngine.Debug.Log($"[LR2] JUNGLE green built: field {greenField} ms, beyond {green.ElapsedMilliseconds} ms");
            JungleGameplay.Build(c);
            return c;
        }

        public static int AfterGeometry(JungleContext c)
        {
            Physics.SyncTransforms();
            float x = JunglePlan.HalfX, z = JunglePlan.HalfZ;
            Closed(c, new Vector3(0f, 0f, -z - 20f), new Vector3(200f, 60f, 40f));
            Closed(c, new Vector3(0f, 0f, z + 20f), new Vector3(200f, 60f, 40f));
            Closed(c, new Vector3(-x - 20f, 0f, 0f), new Vector3(40f, 60f, 200f));
            Closed(c, new Vector3(x + 20f, 0f, 0f), new Vector3(40f, 60f, 200f));
            // Keep bots off the high inaccessible cargo plane wing and control hut roof
            Closed(c, new Vector3(24f, 6.2f, 2f), new Vector3(14f, 2.5f, 16f));
            Closed(c, new Vector3(39.5f, 7.2f, -16f), new Vector3(9f, 2.5f, 13f));
            var surface = c.Root.gameObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle, LR2Layers.PlayerClip);
            surface.BuildNavMesh();
            int cover = JungleGameplay.CoverPoints(c);
            JungleMinimap.Place(c);
            return cover;
        }

        private static void Closed(JungleContext c, Vector3 at, Vector3 size)
        {
            var go = JungleContext.Child(c.Gameplay, "NoWalk").gameObject;
            go.transform.position = at;
            var v = go.AddComponent<NavMeshModifierVolume>();
            v.center = Vector3.zero;
            v.size = size;
            v.area = 1;
        }

        private static Transform Under(Transform parent, string name)
        {
            var t = parent.Find(name);
            return t != null ? t : JungleContext.Child(parent, name);
        }
    }
}
