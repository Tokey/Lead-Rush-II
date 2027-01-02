using System.Diagnostics;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: runtime trial host for Redrock Pit (<c>-lr2Mars</c>). Strips AimLab geometry,
    /// applies Mars world rules, builds the canyon outpost and NavMesh, and wakes MatchManager.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class LR2MarsHost : MonoBehaviour
    {
        private void Start()
        {
            var clock = Stopwatch.StartNew();
            var scene = gameObject.scene;
            LR2World.ApplyScene(MarsPlan.SceneName);

            if (LR2BuiltMaps.Baked(scene))
            {
                LR2Mars.Built = true;
                foreach (var g in scene.GetRootGameObjects())
                    if (g.name == MarsPlan.RootName) LR2Mars.Root = g.transform;
                AfterBuild();
                return;
            }

            var before = LR2BuiltMaps.Kept();
            ClearHost();
            ForceMatchMode();
            var ctx = LR2MarsBuild.Build(null, false);
            LR2Mars.Context = ctx;
            LR2Mars.Root = ctx.Root;
            long builtMs = clock.ElapsedMilliseconds;
            int cover = LR2MarsBuild.AfterGeometry(ctx);
            BorrowCrates(ctx);
            ctx.Gameplay.GetComponentInChildren<MarsSpawnSet>()?.Apply();
            LR2Mars.Built = true;

            Debug.Log($"[LR2] MARS built in {clock.ElapsedMilliseconds} ms (geo {builtMs} ms): {ctx.Solids} solids, {ctx.Merged} merged meshes, {ctx.Triangles} tris, {cover} cover points, {ctx.StaticLights.Count} lights, {ctx.BadNormals} normals mended");
            AfterBuild();
            LR2BuiltMaps.LetGo(before);
            LR2MapHash.Log(MarsPlan.SceneName, ctx.Root);

            if (LR2Mars.Waiting != null) LR2Mars.Waiting.enabled = true;
            LR2Mars.Waiting = null;
        }

        private void AfterBuild()
        {
            MarsAtmosphere.Begin(this);
            MarsGameplay.BuildBotPosts();
            if (LR2Edition.Research && LR2RunFlags.HasFlag("-lr2MarsCheck")) gameObject.AddComponent<MarsCheck>();
        }

        private void OnDestroy()
        {
            MarsAtmosphere.TearDown();
            if (LR2Mars.Context != null)
            {
                foreach (var m in LR2Mars.Context.MergedMeshes) if (m != null && Application.isPlaying) Destroy(m);
                if (LR2Mars.Context.Minimap != null && Application.isPlaying) Destroy(LR2Mars.Context.Minimap);
                MarsShape.ForgetUnitCube();
                LR2Mars.Built = false;
                LR2Mars.Context = null;
                MarsMaterials.Forget();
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
            s.name = "MatchSettings_Mars (runtime)";
            s.mode = GameModeType.TeamDeathmatch;
            s.friendlyBots = 5;
            s.enemyBots = 6;
            s.scoreLimit = 60;
            s.timeLimitSeconds = 600f;
            s.countdownSeconds = 3f;
            LR2Session.PendingSettings = s;
        }

        private void BorrowCrates(MarsContext c)
        {
            AmmoCrate from = null;
            foreach (var g in gameObject.scene.GetRootGameObjects())
                foreach (var a in g.GetComponentsInChildren<AmmoCrate>(true))
                    if (from == null && !a.IsGrenadeStation) from = a;
            if (from == null) return;
            var home = MarsContext.Child(c.Gameplay, "Crates");
            foreach (var p in MarsPlan.Crates)
            {
                var copy = Instantiate(from.gameObject, p, Quaternion.identity, home);
                copy.name = from.name;
                copy.SetActive(true);
            }
        }
    }
}
