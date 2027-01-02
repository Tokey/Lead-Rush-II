using UnityEngine.AI;
using System.Diagnostics;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LR2.World.Desert
{
    /// <summary>
    /// Run-time host for <c>-lr2Desert</c>: clears Aim Lab scenery, runs <see cref="LR2DesertBuild"/>, builds NavMesh,
    /// places cover & minimap, starts atmosphere/sandstorm/motion/ambience, and releases the waiting <see cref="MatchManager"/>.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class LR2DesertHost : MonoBehaviour
    {
        private void Start()
        {
            var clock = Stopwatch.StartNew();
            var scene = gameObject.scene;
            _built = true;
            if (LR2Desert.Baked(scene))
            {
                LR2Desert.Built = true;
                foreach (var g in scene.GetRootGameObjects()) if (g.name == LR2DesertBuild.RootName) LR2Desert.Root = g.transform;
                AfterBuild();
                return;
            }

            var before = LR2BuiltMaps.Kept();
            DesertContext ctx = null;
            try
            {
                ClearHost();
                ForceMatchMode(); LR2BuildClock.Begin("desert");
                ctx = LR2DesertBuild.Build(null, false);
                LR2Desert.Context = ctx;
                LR2Desert.Root = ctx.Root;
                long built = clock.ElapsedMilliseconds;
                int cover = LR2DesertBuild.AfterGeometry(ctx); LR2BuildClock.Mark("nav and cover");
                BorrowCrates(ctx); LR2BuildClock.Mark("crates"); LR2BuildClock.End();
                var spawns = ctx.Gameplay.GetComponentInChildren<DesertSpawnSet>();
                if (spawns != null) spawns.Apply();
                long nav = clock.ElapsedMilliseconds;
                LR2Desert.Built = true;
                Debug.Log($"[LR2] DESERT built in {nav} ms (geometry {built}, nav/cover/minimap {nav - built}): {ctx.Solids} solids, "
                    + $"{ctx.OwnRenderers} own and {ctx.Merged} merged renderers, {ctx.Triangles} merged tris, {cover} cover points");
                Debug.Log("[LR2] DESERT materials: " + DesertMaterials.Describe());
                AfterBuild();
            }
            catch (System.Exception e)
            {
                // the match starts all the same: without its start nobody gets out from behind the loading curtain
                Debug.LogError("[LR2] DESERT: the map was not built to its end: " + e);
            }
            LR2BuiltMaps.LetGo(before);
            if (ctx != null) LR2MapHash.Log(DesertPlan.SceneName, ctx.Root);
            if (LR2Desert.Waiting != null) LR2Desert.Waiting.enabled = true;
            LR2Desert.Waiting = null;
        }

        private void AfterBuild()
        {
            DesertAtmosphere.Begin(this);
            DesertPosts.Build();
            if (LR2Edition.Research && LR2RunFlags.HasFlag("-lr2DesertCheck")) gameObject.AddComponent<DesertCheck>();
            if (LR2Edition.Research && LR2RunFlags.HasFlag("-lr2MapCost")) { var cost = gameObject.AddComponent<LR2MapCost>(); cost.root = LR2Desert.Root; cost.map = "DESERT"; }
        }

        private bool _built;

        private void OnDestroy()
        {
            if (!_built) return;   // Root may already be destroyed at scene unload
            Debug.Log("[LR2] DESERT unload: pictures and materials freed");
            LR2Desert.Built = false;
            LR2Desert.Context = null;
            DesertSandstorm.ResetStatic();
            DesertMaterials.Forget();
            DesertLandMats.Forget();
            DesertLifeMaterials.Forget();
            DesertLifeGround.Forget();
            TownMats.Forget();
            OilMats.Forget();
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
            s.name = "MatchSettings_Desert (runtime)";
            s.mode = GameModeType.TeamDeathmatch;
            s.friendlyBots = 5;
            s.enemyBots = 6;
            s.scoreLimit = 60;
            s.timeLimitSeconds = 600f;
            s.countdownSeconds = 3f;
            LR2Session.PendingSettings = s;
        }

        private void BorrowCrates(DesertContext c)
        {
            var at = new System.Collections.Generic.List<Vector3>();
            foreach (var p in DesertPlan.Crates) at.Add(new Vector3(p.x, DesertPlan.GroundY(p.x, p.z), p.z));
            if (LR2CrateCopies.Put(gameObject.scene, at, DesertContext.Child(c.Gameplay, "Crates"), c.MergedMeshes) == 0)
                Debug.LogWarning("[LR2] DESERT: no ammunition crate to borrow");
        }
    }

    public static class LR2DesertBuild
    {
        public const string RootName = "Desert";

        public static DesertContext Build(Transform root, bool editor)
        {
            var c = new DesertContext { Editor = editor };
            c.Root = root != null ? root : new GameObject(RootName).transform;
            var env = Under(c.Root, "Environment");
            c.Structures = Under(env, "Structures");
            c.Props = Under(env, "Props");
            c.Background = Under(env, "Background");
            c.Gameplay = Under(c.Root, "Gameplay");
            try
            {
            LR2LatePictures.Begin(editor);
            // the town and the ground first in the queue of the other threads: they take longest
            DesertTown.Begin(c);
            DesertTerrain.Begin(c);
            DesertLandMats.Forget();
            DesertLandMats.Prepaint(); LR2BuildClock.Mark("start");
            DesertLand.Begin(c);
            DesertOilField.Build(c); LR2BuildClock.Mark("oil");
            DesertDressing.Build(c); LR2BuildClock.Mark("dressing");
            DesertLand.Build(c); LR2BuildClock.Mark("land");
            DesertTerrain.Build(c); LR2BuildClock.Mark("terrain");
            DesertTown.Build(c); LR2BuildClock.Mark("town");   // the largest part: its thread gets the time of the others
            // small things last: they ask the physics scene what already stands
            c.Cook.Flush();
            DesertLife.Build(c); LR2BuildClock.Mark("life");
            c.Finish(); LR2BuildClock.Mark("merge");
            DesertOilField.Finish(); LR2BuildClock.Mark("oil end");
            DesertLand.Finish(c); LR2BuildClock.Mark("land far");
            DesertLandPaint.Finish(); LR2BuildClock.Mark("paint");
            DesertGameplay.Build(c); LR2BuildClock.Mark("gameplay");
            c.Cells.Finish(c.MergedMeshes); LR2BuildClock.Mark("squares");
            DesertLandMats.FillIn(); LR2LatePictures.Fill(); LR2BuildClock.Mark("pictures");
            return c;
            }
            catch
            {
                // nothing started beside the build may be left over for the next one
                DesertLand.Abort();
                DesertLandPaint.Abort();
                DesertLandMats.Abort();
                LR2LatePictures.Abort();
                DesertOilField.Abort();
                c.Cells.Abort();
                throw;
            }
        }

        public static int AfterGeometry(DesertContext c)
        {
            Physics.SyncTransforms();
            float x = DesertPlan.HalfX, z = DesertPlan.HalfZ;
            Closed(c, new Vector3(0f, 0f, -z - 20f), new Vector3(210f, 60f, 40f));
            Closed(c, new Vector3(0f, 0f, z + 20f), new Vector3(210f, 60f, 40f));
            Closed(c, new Vector3(-x - 20f, 0f, 0f), new Vector3(40f, 60f, 210f));
            Closed(c, new Vector3(x + 20f, 0f, 0f), new Vector3(40f, 60f, 210f));
            // Keep bots off inaccessible storage tank tops
            Closed(c, new Vector3(34f, 8.5f, 18f), new Vector3(16f, 4f, 18f));
            var surface = c.Root.gameObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle, LR2Layers.PlayerClip);
            surface.BuildNavMesh();
            int cover = DesertGameplay.CoverPoints(c);
            DesertMinimap.Place(c);
            return cover;
        }

        private static void Closed(DesertContext c, Vector3 at, Vector3 size)
        {
            var go = DesertContext.Child(c.Gameplay, "NoWalk").gameObject;
            go.transform.position = at;
            var v = go.AddComponent<NavMeshModifierVolume>();
            v.center = Vector3.zero;
            v.size = size;
            v.area = 1;
        }

        private static Transform Under(Transform parent, string name)
        {
            var t = parent.Find(name);
            return t != null ? t : DesertContext.Child(parent, name);
        }
    }
}
