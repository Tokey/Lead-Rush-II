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
            JungleContext ctx = null;
            try
            {
                ClearHost();
                ForceMatchMode(); LR2BuildClock.Begin("jungle");
                ctx = LR2JungleBuild.Build(null, false);
                LR2Jungle.Context = ctx;
                LR2Jungle.Root = ctx.Root;
                long built = clock.ElapsedMilliseconds;
                int cover = LR2JungleBuild.AfterGeometry(ctx); LR2BuildClock.Mark("nav and cover");
                BorrowCrates(ctx); LR2BuildClock.Mark("crates"); LR2BuildClock.End();
                var spawns = ctx.Gameplay.GetComponentInChildren<JungleSpawnSet>();
                if (spawns != null) spawns.Apply();
                long nav = clock.ElapsedMilliseconds;
                LR2Jungle.Built = true;
                Debug.Log($"[LR2] JUNGLE built in {nav} ms (geometry {built}, nav/cover/minimap {nav - built}): {ctx.Solids} solids, "
                    + $"{ctx.OwnRenderers} own and {ctx.Merged} merged renderers, {ctx.Triangles} merged tris, {cover} cover points, "
                    + $"{JungleFoliageCover.Count} dense plant volumes");
                Debug.Log("[LR2] JUNGLE materials: " + JungleMaterials.Describe());
                AfterBuild();
            }
            catch (System.Exception e)
            {
                // the match starts all the same: without its start nobody gets out from behind the loading curtain
                Debug.LogError("[LR2] JUNGLE: the map was not built to its end: " + e);
            }
            LR2BuiltMaps.LetGo(before);
            if (ctx != null) LR2MapHash.Log(JunglePlan.SceneName, ctx.Root);
            if (LR2Jungle.Waiting != null) LR2Jungle.Waiting.enabled = true;
            LR2Jungle.Waiting = null;
        }

        private void AfterBuild()
        {
            JungleAtmosphere.Begin(this);
            LR2RainImpacts.MergedMap = LR2Jungle.Root;
            WeatherSystem.StreakGain = new Vector3(LR2RunFlags.Number("-lr2StreakWide", 2.2f), LR2RunFlags.Number("-lr2StreakClear", 1.7f), LR2RunFlags.Number("-lr2StreakBright", 1.3f));
            JunglePosts.Build();
            if (LR2Edition.Research && LR2RunFlags.HasFlag("-lr2JungleCheck")) gameObject.AddComponent<JungleCheck>();
            if (LR2Edition.Research && LR2RunFlags.HasFlag("-lr2MapCost"))
            {
                var cost = gameObject.AddComponent<LR2MapCost>();
                cost.root = LR2Jungle.Root; cost.map = "JUNGLE";
                cost.extra.Add(("plants", off => JungleFoliageRenderer.Hide = off));
                cost.extra.Add(("plant shadows", off => JungleFoliageRenderer.NoShadows = off));
            }
        }

        private bool _built;

        private void OnDestroy()
        {
            if (!_built) return;   // Root may already be destroyed at scene unload
            Debug.Log("[LR2] JUNGLE unload: pictures and materials freed");
            LR2Jungle.Built = false;
            LR2RainImpacts.MergedMap = null;
            WeatherSystem.StreakGain = Vector3.one;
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
            var at = new System.Collections.Generic.List<Vector3>();
            foreach (var p in JunglePlan.Crates) at.Add(new Vector3(p.x, JunglePlan.GroundY(p.x, p.z), p.z));
            if (LR2CrateCopies.Put(gameObject.scene, at, JungleContext.Child(c.Gameplay, "Crates"), c.MergedMeshes) == 0)
                Debug.LogWarning("[LR2] JUNGLE: no ammunition crate to borrow");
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
            try
            {
                // the pictures are painted on other threads while the things people built go up
                JungleLandGround.Begin();
                LR2LatePictures.Begin(editor);
                JungleGreenAtlas.PaintAhead();
                JungleStructures.Begin(c);
                JungleTerrain.Paint(c); LR2BuildClock.Mark("paint start");
                JungleDressing.Build(c); LR2BuildClock.Mark("dressing");
                JungleTerrain.Build(c); LR2BuildClock.Mark("terrain");
                JungleStructures.Build(c); c.Cook.Flush(); LR2BuildClock.Mark("ruin");
                var green = System.Diagnostics.Stopwatch.StartNew();
                JungleGreen.Field(c); LR2BuildClock.Mark("green");
                long greenField = green.ElapsedMilliseconds;
                JungleEvents.Build(c);
                JungleRuinDress.Events(c); LR2BuildClock.Mark("events");
                c.Finish(); LR2BuildClock.Mark("merge");
                green.Restart();
                JungleGreen.Beyond(c); LR2BuildClock.Mark("green far");
                UnityEngine.Debug.Log($"[LR2] JUNGLE green built: field {greenField} ms, beyond {green.ElapsedMilliseconds} ms");
                JungleGameplay.Build(c); LR2BuildClock.Mark("gameplay");
                c.Cells.Finish(c.MergedMeshes); LR2BuildClock.Mark("squares");
                JungleTerrain.Pictures(); LR2BuildClock.Mark("pictures");
                return c;
            }
            catch
            {
                // nothing started beside the build may be left over for the next one
                LR2Later.Abort();
                LR2LatePictures.Abort();
                c.Cells.Abort();
                throw;
            }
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
