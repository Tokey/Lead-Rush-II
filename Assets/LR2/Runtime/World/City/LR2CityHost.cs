using System.Diagnostics;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Debug = UnityEngine.Debug;

namespace LR2.World.City
{
    /// <summary>
    /// The run-time city (<c>-lr2City</c>): takes the Aim Lab's own things away, builds the map with <see cref="LR2CityBuild"/>, makes the
    /// nav mesh, and sees to it that a normal match runs on it. It works in its Start, after all sceneLoaded hooks, some of which empty the
    /// lists the city fills; <see cref="MatchManager"/> waits for it (<see cref="LR2City.Waiting"/>). In the baked scene it only starts what lives at run time.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class LR2CityHost : MonoBehaviour
    {
        private void Start()
        {
            var clock = Stopwatch.StartNew();
            var scene = gameObject.scene;
            if (scene.name == CityPlan.SceneName)
            {
                LR2City.Built = true;
                foreach (var g in scene.GetRootGameObjects()) if (g.name == LR2CityBuild.RootName) LR2City.Root = g.transform;
                AfterBuild();
                return;
            }
            ClearHost();
            ForceMatchMode();
            var ctx = LR2CityBuild.Build(null, false);
            LR2City.Context = ctx;
            LR2City.Root = ctx.Root;
            long built = clock.ElapsedMilliseconds;
            int cover = LR2CityBuild.AfterGeometry(ctx);
            BorrowCrates(ctx);
            ctx.Gameplay.GetComponentInChildren<CitySpawnSet>().Apply();
            long nav = clock.ElapsedMilliseconds;
            LR2City.Built = true;
            Debug.Log($"[LR2] CITY built in {clock.ElapsedMilliseconds} ms (geometry {built}, nav mesh, cover and map picture {nav - built}): {ctx.Solids} solids, "
                + $"{ctx.OwnRenderers} own and {ctx.Merged} merged renderers, {ctx.Triangles} merged triangles, {cover} cover points, participants {LR2.Combat.Combatant.All.Count}");
            Debug.Log("[LR2] CITY materials: " + CityMaterials.Describe());
            AfterBuild();
            if (LR2City.Waiting != null) LR2City.Waiting.enabled = true;     // its Start comes now
            LR2City.Waiting = null;
        }

        private void AfterBuild()
        {
            CityAtmosphere.Begin(this);
            CityPosts.Build();
            gameObject.AddComponent<CityShots>();
            if (LR2RunFlags.HasFlag("-lr2CityPostShots")) gameObject.AddComponent<CityPostShots>();
            if (LR2RunFlags.HasFlag("-lr2CityCheck")) gameObject.AddComponent<CityCheck>();
        }

        private void OnDestroy()
        {
            if (LR2City.Root == null || LR2City.Context == null) return;
            LR2City.Built = false;
            LR2City.Context = null;
            CityMaterials.Forget();
        }

        /// <summary>The Aim Lab keeps its match systems, its sun and its volume; the bay, its lamps, its spawns and its nav mesh go.</summary>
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

        /// <summary>The scene's default settings are those of the drone range: a match that was started for it becomes a team fight. A mode somebody
        /// chose stays.</summary>
        private static void ForceMatchMode()
        {
            var s = LR2Session.PendingSettings != null ? LR2Session.PendingSettings : LR2Session.ActiveSettings;
            if (s != null && s.mode != GameModeType.AimLab) return;
            s = ScriptableObject.CreateInstance<MatchSettings>();
            s.name = "MatchSettings_City (runtime)";
            s.mode = GameModeType.TeamDeathmatch;
            s.friendlyBots = 5;
            s.enemyBots = 6;
            s.scoreLimit = 60;
            s.timeLimitSeconds = 600f;
            s.countdownSeconds = 3f;
            LR2Session.PendingSettings = s;
        }

        /// <summary>The two ammunition crates of the Aim Lab (a prefab, so code alone cannot make one), copied to the four places of the plan.</summary>
        private void BorrowCrates(CityContext c)
        {
            AmmoCrate from = null;
            foreach (var g in gameObject.scene.GetRootGameObjects())
                foreach (var a in g.GetComponentsInChildren<AmmoCrate>(true)) if (from == null && !a.IsGrenadeStation) from = a;
            if (from == null) { Debug.LogWarning("[LR2] CITY: no ammunition crate to borrow"); return; }
            var home = CityContext.Child(c.Gameplay, "Crates");
            foreach (var p in CityPlan.Crates)
            {
                var copy = Instantiate(from.gameObject, p, Quaternion.identity, home);
                copy.name = from.name;
                copy.SetActive(true);
            }
        }
    }

    /// <summary>The one generator of the map: the run-time trial and the editor bake both call it.</summary>
    public static class LR2CityBuild
    {
        public const string RootName = "Manhattan";

        public static CityContext Build(Transform root, bool editor)
        {
            var c = new CityContext { Editor = editor };
            c.Root = root != null ? root : new GameObject(RootName).transform;
            var env = Under(c.Root, "Environment");
            c.Structures = Under(env, "Structures");
            c.Props = Under(env, "Props");
            c.Background = Under(env, "Background");
            c.Gameplay = Under(c.Root, "Gameplay");
            CityCore.Build(c);
            CityArchitecture.Build(c);
            CityDressing.Build(c);
            LR2CityEvents.Build(c);
            c.Finish();
            CityGameplay.Build(c);
            return c;
        }

        /// <summary>Second half, trial and bake alike: nav mesh, cover points, map picture. Returns the number of cover points. The bake saves
        /// <c>NavMeshSurface.navMeshData</c>, the picture of <see cref="MinimapData"/> and <see cref="CityContext.MergedMeshes"/> as assets.</summary>
        public static int AfterGeometry(CityContext c)
        {
            Physics.SyncTransforms();
            // nobody walks outside the play area nor on roofs without a way up: no nav mesh there, or a point just past the edge finds it
            float x = CityPlan.HalfX, z = CityPlan.HalfZ;
            Closed(c, new Vector3(0f, 0f, -z - 20f), new Vector3(200f, 60f, 40f));
            Closed(c, new Vector3(0f, 0f, z + 20f), new Vector3(200f, 60f, 40f));
            Closed(c, new Vector3(-x - 20f, 0f, 0f), new Vector3(40f, 60f, 200f));
            Closed(c, new Vector3(x + 20f, 0f, 0f), new Vector3(40f, 60f, 200f));
            foreach (var b in CityPlan.Blocks)
            {
                float roof = b.name == "B1" || b.name == "B2" ? CityPlan.Floor3 : b.name == "C1" || b.name == "C2" ? CityPlan.Roof3 : 0f;
                if (roof > 0f) Closed(c, b.Centre + Vector3.up * roof, new Vector3(b.Size.x, 1.6f, b.Size.y));
            }
            var surface = c.Root.gameObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle, LR2Layers.PlayerClip);
            surface.BuildNavMesh();
            int cover = CityGameplay.CoverPoints(c);
            CityMinimap.Place(c);
            return cover;
        }

        private static void Closed(CityContext c, Vector3 at, Vector3 size)
        {
            var go = CityContext.Child(c.Gameplay, "NoWalk").gameObject;
            go.transform.position = at;
            var v = go.AddComponent<NavMeshModifierVolume>();
            v.center = Vector3.zero;
            v.size = size;
            v.area = 1;      // Not Walkable
        }

        private static Transform Under(Transform parent, string name)
        {
            var t = parent.Find(name);
            return t != null ? t : CityContext.Child(parent, name);
        }
    }
}
