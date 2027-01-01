using System.Diagnostics;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LR2.World.Moon
{
    /// <summary>
    /// B434: runtime trial host for Selena Base (<c>-lr2Moon</c>). Strips AimLab geometry,
    /// applies Moon world rules, builds the lunar colony and NavMesh, and wakes MatchManager.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class LR2MoonHost : MonoBehaviour
    {
        private void Start()
        {
            var clock = Stopwatch.StartNew();
            var scene = gameObject.scene;
            LR2World.ApplyScene(MoonPlan.SceneName);

            if (LR2BuiltMaps.Baked(scene))
            {
                LR2Moon.Built = true;
                foreach (var g in scene.GetRootGameObjects())
                    if (g.name == MoonPlan.RootName) LR2Moon.Root = g.transform;
                AfterBuild();
                return;
            }

            var before = LR2BuiltMaps.Kept();
            ClearHost();
            ForceMatchMode();
            var ctx = LR2MoonBuild.Build(null, false);
            LR2Moon.Context = ctx;
            LR2Moon.Root = ctx.Root;
            long builtMs = clock.ElapsedMilliseconds;
            int cover = LR2MoonBuild.AfterGeometry(ctx);
            BorrowCrates(ctx);
            ctx.Gameplay.GetComponentInChildren<MoonSpawnSet>()?.Apply();
            LR2Moon.Built = true;

            Debug.Log($"[LR2] MOON built in {clock.ElapsedMilliseconds} ms (geo {builtMs} ms): {ctx.Solids} solids, {ctx.Merged} merged meshes, {ctx.Triangles} tris, {cover} cover points, {ctx.StaticLights.Count} lights");
            AfterBuild();
            LR2BuiltMaps.LetGo(before);
            LR2MapHash.Log(MoonPlan.SceneName, ctx.Root);

            if (LR2Moon.Waiting != null) LR2Moon.Waiting.enabled = true;
            LR2Moon.Waiting = null;
        }

        private void AfterBuild()
        {
            MoonAtmosphere.Begin(this);
            MoonGameplay.BuildBotPosts();
            gameObject.AddComponent<MoonUnstick>();
            if (LR2Edition.Research && LR2RunFlags.HasFlag("-lr2MoonCheck")) gameObject.AddComponent<MoonCheck>();
            if (LR2Edition.Research && LR2RunFlags.HasFlag("-lr2MoonPerf")) gameObject.AddComponent<MoonPerf>();
        }

        private void OnDestroy()
        {
            MoonAtmosphere.TearDown();
            if (LR2Moon.Context != null)
            {
                foreach (var m in LR2Moon.Context.MergedMeshes) if (m != null && Application.isPlaying) Destroy(m);
                if (LR2Moon.Context.Minimap != null && Application.isPlaying) Destroy(LR2Moon.Context.Minimap);
                MoonShape.ForgetUnitCube();
                MoonBreachFx.Forget();
                LR2Moon.Built = false;
                LR2Moon.Context = null;
                MoonMaterials.Forget();
                MoonDecals.Forget();
                LR2.Characters.LR2SpaceSuit.Forget();
            }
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
                foreach (var l in g.GetComponentsInChildren<Light>(true))
                    if (l.type != LightType.Directional) l.gameObject.SetActive(false);
                foreach (var m in g.GetComponentsInChildren<MinimapData>(true)) m.gameObject.SetActive(false);
            }
        }

        private static void ForceMatchMode()
        {
            var s = LR2Session.PendingSettings != null ? LR2Session.PendingSettings : LR2Session.ActiveSettings;
            if (s != null && s.mode != GameModeType.AimLab) return;
            s = ScriptableObject.CreateInstance<MatchSettings>();
            s.name = "MatchSettings_Moon (runtime)";
            s.mode = GameModeType.TeamDeathmatch;
            s.friendlyBots = 5;
            s.enemyBots = 6;
            s.scoreLimit = 60;
            s.timeLimitSeconds = 600f;
            s.countdownSeconds = 3f;
            LR2Session.PendingSettings = s;
        }

        private void BorrowCrates(MoonContext c)
        {
            AmmoCrate from = null;
            foreach (var g in gameObject.scene.GetRootGameObjects())
                foreach (var a in g.GetComponentsInChildren<AmmoCrate>(true))
                    if (from == null && !a.IsGrenadeStation) from = a;
            if (from == null) return;
            var home = MoonContext.Child(c.Gameplay, "Crates");
            foreach (var p in MoonPlan.Crates)
            {
                var copy = Instantiate(from.gameObject, p, Quaternion.identity, home);
                copy.name = from.name;
                copy.SetActive(true);
            }
        }
    }
}
